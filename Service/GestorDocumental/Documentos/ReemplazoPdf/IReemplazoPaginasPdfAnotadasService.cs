using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using iText.Kernel.Pdf;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Common.Audit;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Common.Audit;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Services.Service.GestorDocumental.Documentos.FirmaElectronica;
using MiApp.Services.Service.GestorDocumental.Documentos.PdfTools;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ReemplazoPdf
{
    public interface IReemplazoPaginasPdfAnotadasService
    {
        Task<AppResponses<ReemplazarPaginasPdfAnotadasResponse?>> ExecuteAsync(
            ReemplazarPaginasPdfAnotadasRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null,
            CancellationToken cancellationToken = default);
    }

    public sealed class ReemplazoPaginasPdfAnotadasService : IReemplazoPaginasPdfAnotadasService
    {
        private const int MaxAnnotatedPagesPerRequest = 100;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> DocumentLocks = new(StringComparer.OrdinalIgnoreCase);

        private readonly IStorageLargeUploadService _largeUploadService;
        private readonly IStorageUploadPathResolver _uploadPathResolver;
        private readonly IStoragePathResolver _storagePathResolver;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IFirmaElectronicaDocumentoService _firmaElectronicaDocumentoService;
        private readonly IReemplazoPdfStorageReplacementExecutor _storageReplacementExecutor;
        private readonly IPdfPageReplacementService _pdfPageReplacementService;
        private readonly ILogger<ReemplazoPaginasPdfAnotadasService> _logger;

        public ReemplazoPaginasPdfAnotadasService(
            IStorageLargeUploadService largeUploadService,
            IStorageUploadPathResolver uploadPathResolver,
            IStoragePathResolver storagePathResolver,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IFirmaElectronicaDocumentoService firmaElectronicaDocumentoService,
            IReemplazoPdfStorageReplacementExecutor storageReplacementExecutor,
            IPdfPageReplacementService pdfPageReplacementService,
            ILogger<ReemplazoPaginasPdfAnotadasService> logger)
        {
            _largeUploadService = largeUploadService;
            _uploadPathResolver = uploadPathResolver;
            _storagePathResolver = storagePathResolver;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _locationRepository = locationRepository;
            _firmaElectronicaDocumentoService = firmaElectronicaDocumentoService;
            _storageReplacementExecutor = storageReplacementExecutor;
            _pdfPageReplacementService = pdfPageReplacementService;
            _logger = logger;
        }

        public async Task<AppResponses<ReemplazarPaginasPdfAnotadasResponse?>> ExecuteAsync(
            ReemplazarPaginasPdfAnotadasRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null,
            CancellationToken cancellationToken = default)
        {
            var requestId = Guid.NewGuid().ToString("N");
            var started = DateTime.UtcNow;

            try
            {
                var validation = ValidateRequest(request, defaultDbAlias, usuario, usuarioId);
                if (validation != null)
                {
                    return validation;
                }

                var moduloRegistro = AuditModuleCatalog.Docuarchi;
                if (!string.IsNullOrWhiteSpace(request.ModuloRegistro)
                    && !AuditModuleCatalog.TryNormalize(request.ModuloRegistro, out moduloRegistro))
                {
                    return Validation("ModuloRegistro", "ModuloRegistro invalido");
                }

                var nombreGabinete = request.NombreGabinete.Trim();
                var documentLock = DocumentLocks.GetOrAdd($"{nombreGabinete}:{request.IdDocumento}", _ => new SemaphoreSlim(1, 1));
                await documentLock.WaitAsync(cancellationToken);

                try
                {
                    _logger.LogInformation(
                        "Inicio reemplazo paginas PDF anotadas requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} usuarioId={UsuarioId} fase={Fase}",
                        requestId,
                        nombreGabinete,
                        request.IdDocumento,
                        usuarioId,
                        "start");

                    var target = await ResolveTargetAsync(nombreGabinete, request.IdDocumento, defaultDbAlias.Trim(), usuario, requestId);
                    if (!target.Success)
                    {
                        return Validation(target.Field, target.Message);
                    }

                    if (!string.Equals(Path.GetExtension(target.TargetFile), ".pdf", StringComparison.OrdinalIgnoreCase))
                    {
                        return Validation("storage", "El archivo final debe ser PDF");
                    }

                    var sourceValidation = await ValidateSourceFingerprintAsync(target.TargetFile, request);
                    if (!sourceValidation.Success)
                    {
                        return Validation(sourceValidation.Field, sourceValidation.Message);
                    }

                    var temporalRefs = request.Paginas
                        .Select(x => new PageTemporaryReference(
                            x.PageNumber,
                            ResolvePageRutaTemporalId(request, x),
                            x.ArchivoTemporalId.Trim()))
                        .ToArray();

                    foreach (var group in temporalRefs.GroupBy(x => x.RutaTemporalId, StringComparer.OrdinalIgnoreCase))
                    {
                        await _largeUploadService.EnsureCompletedAsync(
                            group.Key,
                            group.Select(x => x.ArchivoTemporalId).ToArray(),
                            usuarioId);
                    }

                    var tempRoot = _uploadPathResolver.GetTempRoot();
                    var pages = new List<PdfPageReplacementItem>();
                    foreach (var pagina in request.Paginas)
                    {
                        var rutaTemporalId = ResolvePageRutaTemporalId(request, pagina);
                        var temporalPath = Path.GetFullPath(_uploadPathResolver.GetFinalFilePath(
                            rutaTemporalId,
                            pagina.ArchivoTemporalId.Trim()));
                        EnsureUnderRoot(temporalPath, tempRoot);

                        if (!File.Exists(temporalPath))
                        {
                            return Validation("archivoTemporalId", "Archivo temporal no existe");
                        }

                        if (!string.Equals(Path.GetExtension(temporalPath), ".pdf", StringComparison.OrdinalIgnoreCase))
                        {
                            return Validation("archivoTemporalId", "El archivo temporal debe ser PDF");
                        }

                        if (!string.IsNullOrWhiteSpace(pagina.HashSha256Esperado))
                        {
                            var actualHash = await ComputeSha256Async(temporalPath);
                            if (!string.Equals(actualHash, pagina.HashSha256Esperado.Trim(), StringComparison.OrdinalIgnoreCase))
                            {
                                return Validation("hashSha256Esperado", "HashSha256Esperado no coincide");
                            }
                        }

                        pages.Add(new PdfPageReplacementItem
                        {
                            PageNumber = pagina.PageNumber,
                            AnnotatedSinglePagePdfPath = temporalPath
                        });
                    }

                    var preparedPdfPath = BuildPreparedPdfPath(nombreGabinete, request.IdDocumento, requestId);
                    var pdfResult = await _pdfPageReplacementService.ReplacePagesWithPdfPagesAsync(
                        new PdfPageReplacementCommand
                        {
                            SourcePdfPath = target.TargetFile,
                            OutputPdfPath = preparedPdfPath,
                            OriginalPdfPassword = request.OriginalPdfPassword,
                            Pages = pages
                        },
                        cancellationToken);

                    var replacement = await ReplacePhysicalFileAndAuditAsync(
                        target.TargetFile,
                        preparedPdfPath,
                        nombreGabinete,
                        request,
                        target.TipoDocumento,
                        moduloRegistro,
                        defaultDbAlias.Trim(),
                        usuario,
                        ipTrans,
                        pdfResult,
                        temporalRefs,
                        sourceValidation.Audit,
                        requestId);

                    await CleanupConsumedTemporariesAsync(preparedPdfPath, temporalRefs, usuarioId, requestId);

                    var durationMs = (long)(DateTime.UtcNow - started).TotalMilliseconds;
                    _logger.LogInformation(
                        "Reemplazo paginas PDF anotadas completado requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} paginasReemplazadas={PaginasReemplazadas} totalPages={TotalPages} duracionMs={DuracionMs} fase={Fase}",
                        requestId,
                        nombreGabinete,
                        request.IdDocumento,
                        string.Join(",", pdfResult.PagesReplaced),
                        pdfResult.TotalPages,
                        durationMs,
                        "completed");

                    return new AppResponses<ReemplazarPaginasPdfAnotadasResponse?>
                    {
                        success = true,
                        message = "OK",
                        data = new ReemplazarPaginasPdfAnotadasResponse
                        {
                            IdDocumento = request.IdDocumento,
                            NombreGabinete = nombreGabinete,
                            PaginasReemplazadas = pdfResult.PagesReplaced,
                            RutaArchivoFinal = replacement.RutaArchivoFinal,
                            RutaRespaldo = replacement.RutaRespaldo,
                            TamanoAnteriorBytes = replacement.TamanoAnteriorBytes,
                            TamanoNuevoBytes = replacement.TamanoNuevoBytes,
                            HashAnteriorSha256 = replacement.HashAnteriorSha256,
                            HashNuevoSha256 = replacement.HashNuevoSha256,
                            RequestId = requestId
                        },
                        meta = new AppMeta { Status = "success" },
                        errors = []
                    };
                }
                finally
                {
                    documentLock.Release();
                }
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "Reemplazo paginas PDF validacion fallo requestId={RequestId}", requestId);
                if (IsPdfPasswordError(ex))
                {
                    return Validation("originalPdfPassword", "El PDF original requiere contrasena o la contrasena suministrada es invalida");
                }

                return Validation("storage", ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reemplazando paginas PDF requestId={RequestId}", requestId);
                return Error("Error reemplazando paginas PDF anotadas", ex.Message);
            }
        }

        private async Task<ReemplazoPdfStorageReplacementResult> ReplacePhysicalFileAndAuditAsync(
            string targetFile,
            string preparedPdfPath,
            string nombreGabinete,
            ReemplazarPaginasPdfAnotadasRequest request,
            string tipoDocumento,
            string moduloRegistro,
            string defaultDbAlias,
            string usuario,
            string? ipTrans,
            PdfPageReplacementResult pdfResult,
            IReadOnlyList<PageTemporaryReference> temporalRefs,
            SourceValidationAudit sourceValidationAudit,
            string requestId)
        {
            return await _storageReplacementExecutor.ExecuteAsync(
                new ReemplazoPdfStorageReplacementCommand
                {
                    TargetFile = targetFile,
                    ReplacementPdfPath = preparedPdfPath,
                    NombreGabinete = nombreGabinete,
                    IdDocumento = request.IdDocumento,
                    RequestId = requestId,
                    DefaultDbAlias = defaultDbAlias,
                    OperationName = "REEMPLAZO_PAGINAS_PDF_ANOTADAS",
                    HashMismatchMessage = "Hash del archivo reemplazado no coincide con el PDF preparado",
                    BuildLogEntry = result =>
                    {
                        var passwordOriginalSuministrado = !string.IsNullOrWhiteSpace(request.OriginalPdfPassword);
                        var pdfFinalReencriptado = !string.IsNullOrWhiteSpace(request.OriginalPdfPassword);
                        var camposJson = JsonSerializer.Serialize(new
                        {
                            idDocumento = request.IdDocumento,
                            rutaTemporalId = string.IsNullOrWhiteSpace(request.RutaTemporalId) ? null : request.RutaTemporalId.Trim(),
                            rutaTemporalIds = temporalRefs.Select(x => x.RutaTemporalId).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                            paginasReemplazadas = pdfResult.PagesReplaced,
                            archivosTemporalesPdf = temporalRefs.Select(x => new
                            {
                                pageNumber = x.PageNumber,
                                rutaTemporalId = x.RutaTemporalId,
                                archivoTemporalId = x.ArchivoTemporalId
                            }).ToArray(),
                            rutaArchivoOriginal = result.RutaArchivoFinal,
                            rutaPdfPreparado = preparedPdfPath.Replace('\\', '/'),
                            rutaRespaldo = result.RutaRespaldo,
                            hashAnterior = result.HashAnteriorSha256,
                            hashNuevo = result.HashNuevoSha256,
                            tamanoAnterior = result.TamanoAnteriorBytes,
                            tamanoNuevo = result.TamanoNuevoBytes,
                            motivo = request.Motivo?.Trim(),
                            modo = "REEMPLAZO_PAGINAS_PDF_ANOTADAS",
                            passwordOriginalSuministrado,
                            pdfFinalReencriptado,
                            sourceDocumentHashSuministrado = sourceValidationAudit.DocumentHashProvided,
                            sourceDocumentHashValidated = sourceValidationAudit.DocumentHashValidated,
                            sourcePageGeometryValidated = sourceValidationAudit.PageGeometryValidated,
                            sourcePageFingerprintValidated = sourceValidationAudit.PageFingerprintValidated,
                            resumenUsuario = ReemplazoPdfAuditSummaryBuilder.BuildAnnotatedPagesHumanSummary(
                                nombreGabinete,
                                request.IdDocumento,
                                pdfResult.PagesReplaced,
                                result,
                                sourceValidationAudit.DocumentHashValidated,
                                sourceValidationAudit.PageGeometryValidated,
                                sourceValidationAudit.PageFingerprintValidated),
                            xmlResumen = ReemplazoPdfAuditSummaryBuilder.BuildAnnotatedPagesXmlSummary(
                                nombreGabinete,
                                request.IdDocumento,
                                pdfResult.PagesReplaced,
                                result,
                                passwordOriginalSuministrado,
                                pdfFinalReencriptado,
                                sourceValidationAudit.DocumentHashValidated,
                                sourceValidationAudit.PageGeometryValidated,
                                sourceValidationAudit.PageFingerprintValidated),
                            totalPaginasOriginal = pdfResult.TotalPages,
                            cantidadPaginasReemplazadas = pdfResult.PagesReplaced.Count
                        });

                        return new LogDocuarchiEntryModel
                        {
                            IdTran = request.IdDocumento,
                            DescOp = string.IsNullOrWhiteSpace(request.DescOp)
                                ? "AGREGA GRAFO PDF"
                                : request.DescOp.Trim(),
                            UserOper = usuario.Trim(),
                            DateTrans = DateTime.UtcNow.Date,
                            RutDocu = result.RutaArchivoFinal,
                            ModuloRegistro = moduloRegistro,
                            Gabinete = nombreGabinete,
                            Campos = camposJson,
                            IpTrans = ipTrans ?? string.Empty,
                            HoraRegistro = DateTime.UtcNow.ToString("HH:mm:ss"),
                            Radicado = string.IsNullOrWhiteSpace(request.Radicado) ? null : request.Radicado.Trim(),
                            IdTareaWorkflow = request.IdTareaWorkflow ?? 0,
                            IdRutaWorkflow = request.IdRutaWorkflow ?? 0,
                            UserPropietario = usuario.Trim(),
                            TipologiaDocumental = string.IsNullOrWhiteSpace(request.TipologiaDocumental)
                                ? tipoDocumento
                                : request.TipologiaDocumental.Trim()
                        };
                    }
                });
        }

        private async Task<ReplacementTargetResolution> ResolveTargetAsync(
            string nombreGabinete,
            long idDocumento,
            string defaultDbAlias,
            string usuario,
            string requestId)
        {
            var location = await _locationRepository.GetLocationByIdAsync(nombreGabinete, idDocumento, defaultDbAlias);
            if (location == null)
            {
                return ReplacementTargetResolution.Failure("idDocumento", "No existe documento en el gabinete");
            }

            var firmaResult = await _firmaElectronicaDocumentoService.GetFirmaElectronicaDocumentoAsync(idDocumento, nombreGabinete, defaultDbAlias);
            if (!firmaResult.success)
            {
                _logger.LogError(
                    "Reemplazo PDF no pudo validar firma electronica requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} usuario={Usuario}",
                    requestId,
                    nombreGabinete,
                    idDocumento,
                    usuario);
                return ReplacementTargetResolution.Failure("idDocumento", "No fue posible validar firma electronica del documento");
            }

            if (firmaResult.data?.FirmadoElectronico == true)
            {
                return ReplacementTargetResolution.Failure("idDocumento", "No se permite reemplazar un documento firmado digitalmente");
            }

            var route = await _routeRepository.GetRouteAsync(nombreGabinete, defaultDbAlias);
            if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
            {
                return ReplacementTargetResolution.Failure("nombreGabinete", "No existe ruta de almacenamiento para el gabinete");
            }

            var folder = _folderPolicy.ResolveFolder(route.RutaAlmacenamiento, nombreGabinete, location.Disco, location.Carpeta);
            var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
            var finalFolder = _storagePathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);

            if (!Directory.Exists(finalFolder))
            {
                return ReplacementTargetResolution.Failure("storage", $"No existe carpeta fisica del documento: {finalFolder}");
            }

            var targetFile = ResolveTargetPdfFile(finalFolder, idDocumento);
            return targetFile == null
                ? ReplacementTargetResolution.Failure("storage", "No se encontro archivo final DIG del documento")
                : ReplacementTargetResolution.Ok(targetFile, location.TipoDocumento);
        }

        private AppResponses<ReemplazarPaginasPdfAnotadasResponse?>? ValidateRequest(
            ReemplazarPaginasPdfAnotadasRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId)
        {
            if (request == null) return Validation("request", "Request requerido");
            if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "Alias requerido");
            if (string.IsNullOrWhiteSpace(usuario)) return Validation("usuario", "Usuario requerido");
            if (usuarioId <= 0) return Validation("usuarioId", "UsuarioId invalido");
            if (string.IsNullOrWhiteSpace(request.NombreGabinete)) return Validation("nombreGabinete", "NombreGabinete requerido");
            if (request.IdDocumento <= 0) return Validation("idDocumento", "IdDocumento invalido");
            if (request.Paginas == null || request.Paginas.Count == 0) return Validation("paginas", "Paginas requerido");
            if (request.Paginas.Count > MaxAnnotatedPagesPerRequest) return Validation("paginas", $"Paginas excede el maximo permitido: {MaxAnnotatedPagesPerRequest}");
            if (request.IdTareaWorkflow.HasValue && request.IdTareaWorkflow.Value < 0) return Validation("idTareaWorkflow", "IdTareaWorkflow invalido");
            if (request.IdRutaWorkflow.HasValue && request.IdRutaWorkflow.Value < 0) return Validation("idRutaWorkflow", "IdRutaWorkflow invalido");

            var duplicatePages = request.Paginas.GroupBy(x => x.PageNumber).Where(x => x.Count() > 1).Select(x => x.Key).ToArray();
            if (duplicatePages.Length > 0)
            {
                return Validation("pageNumber", $"PageNumber duplicado: {string.Join(",", duplicatePages)}");
            }

            foreach (var pagina in request.Paginas)
            {
                if (pagina.PageNumber <= 0) return Validation("pageNumber", "PageNumber debe ser mayor a cero");
                if (string.IsNullOrWhiteSpace(pagina.RutaTemporalId) && string.IsNullOrWhiteSpace(request.RutaTemporalId))
                {
                    return Validation("rutaTemporalId", "RutaTemporalId requerido por pagina");
                }

                if (string.IsNullOrWhiteSpace(pagina.ArchivoTemporalId)) return Validation("archivoTemporalId", "ArchivoTemporalId requerido");
                if (!string.IsNullOrWhiteSpace(pagina.ContentType)
                    && !string.Equals(pagina.ContentType.Trim(), "application/pdf", StringComparison.OrdinalIgnoreCase))
                {
                    return Validation("contentType", "ContentType debe ser application/pdf");
                }
            }

            return null;
        }

        private static async Task<SourceValidationResult> ValidateSourceFingerprintAsync(
            string targetFile,
            ReemplazarPaginasPdfAnotadasRequest request)
        {
            var hashProvided = !string.IsNullOrWhiteSpace(request.SourceDocumentHashSha256);
            var anyGeometryProvided = request.Paginas.Any(x =>
                x.SourcePageWidth.HasValue
                || x.SourcePageHeight.HasValue
                || x.SourcePageRotation.HasValue);
            var anyPageFingerprintProvided = request.Paginas.Any(x => !string.IsNullOrWhiteSpace(x.SourcePageFingerprintSha256));

            if (!hashProvided && !anyGeometryProvided && !anyPageFingerprintProvided)
            {
                return SourceValidationResult.Ok(new SourceValidationAudit(false, false, false, false));
            }

            var documentHashValidated = false;
            if (hashProvided)
            {
                var currentHash = await ComputeSha256Async(targetFile);
                if (!string.Equals(currentHash, request.SourceDocumentHashSha256!.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    return SourceValidationResult.Failure(
                        "sourceDocumentHashSha256",
                        "El PDF original actual no coincide con la version renderizada por el frontend");
                }

                documentHashValidated = true;
            }

            var pageGeometryValidated = false;
            var pageFingerprintValidated = false;
            using var source = new PdfDocument(new PdfReader(
                targetFile,
                BuildReaderProperties(request.OriginalPdfPassword)));
            var totalPages = source.GetNumberOfPages();

            foreach (var pagina in request.Paginas)
            {
                if (pagina.PageNumber > totalPages)
                {
                    return SourceValidationResult.Failure("pageNumber", $"PageNumber fuera de rango: {pagina.PageNumber}");
                }

                var page = source.GetPage(pagina.PageNumber);
                var size = page.GetPageSize();
                var rotation = page.GetRotation();

                if (pagina.SourcePageWidth.HasValue && !SameDimension(size.GetWidth(), pagina.SourcePageWidth.Value))
                {
                    return SourceValidationResult.Failure("sourcePageWidth", $"SourcePageWidth no coincide para PageNumber {pagina.PageNumber}");
                }

                if (pagina.SourcePageHeight.HasValue && !SameDimension(size.GetHeight(), pagina.SourcePageHeight.Value))
                {
                    return SourceValidationResult.Failure("sourcePageHeight", $"SourcePageHeight no coincide para PageNumber {pagina.PageNumber}");
                }

                if (pagina.SourcePageRotation.HasValue && rotation != pagina.SourcePageRotation.Value)
                {
                    return SourceValidationResult.Failure("sourcePageRotation", $"SourcePageRotation no coincide para PageNumber {pagina.PageNumber}");
                }

                if (pagina.SourcePageWidth.HasValue || pagina.SourcePageHeight.HasValue || pagina.SourcePageRotation.HasValue)
                {
                    pageGeometryValidated = true;
                }

                if (!string.IsNullOrWhiteSpace(pagina.SourcePageFingerprintSha256))
                {
                    var expectedFingerprint = pagina.SourcePageFingerprintSha256.Trim();
                    var currentFingerprint = BuildPageMetadataFingerprint(size.GetWidth(), size.GetHeight(), rotation);
                    if (!string.Equals(currentFingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase))
                    {
                        return SourceValidationResult.Failure(
                            "sourcePageFingerprintSha256",
                            $"SourcePageFingerprintSha256 no coincide para PageNumber {pagina.PageNumber}");
                    }

                    pageFingerprintValidated = true;
                }
            }

            return SourceValidationResult.Ok(new SourceValidationAudit(
                hashProvided,
                documentHashValidated,
                pageGeometryValidated,
                pageFingerprintValidated));
        }

        private static ReaderProperties BuildReaderProperties(string? password)
        {
            var properties = new ReaderProperties();
            if (!string.IsNullOrWhiteSpace(password))
            {
                properties.SetPassword(Encoding.UTF8.GetBytes(password));
            }

            return properties;
        }

        private static bool SameDimension(double actual, double expected)
        {
            return Math.Abs(actual - expected) <= 0.01;
        }

        private static string BuildPageMetadataFingerprint(double width, double height, int rotation)
        {
            var normalized = FormattableString.Invariant($"{width:0.###}|{height:0.###}|{rotation}");
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalized));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static string ResolvePageRutaTemporalId(
            ReemplazarPaginasPdfAnotadasRequest request,
            PaginaPdfAnotadaTemporalDto pagina)
        {
            return string.IsNullOrWhiteSpace(pagina.RutaTemporalId)
                ? request.RutaTemporalId!.Trim()
                : pagina.RutaTemporalId.Trim();
        }

        private static bool IsPdfPasswordError(Exception ex)
        {
            var current = ex;
            while (current != null)
            {
                var message = current.Message ?? string.Empty;
                if (message.Contains("Bad user password", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("password is not provided", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("wrong password", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                current = current.InnerException;
            }

            return false;
        }

        private string BuildPreparedPdfPath(string nombreGabinete, long idDocumento, string requestId)
        {
            var tempRoot = _uploadPathResolver.GetTempRoot();
            var preparedDir = Path.GetFullPath(Path.Combine(tempRoot, "replacement-prepared", nombreGabinete, idDocumento.ToString(), requestId));
            EnsureUnderRoot(preparedDir, tempRoot);
            Directory.CreateDirectory(preparedDir);

            var preparedPath = Path.GetFullPath(Path.Combine(preparedDir, $"DIG{idDocumento:D8}_prepared.pdf"));
            EnsureUnderRoot(preparedPath, tempRoot);
            return preparedPath;
        }

        private string BuildBackupPath(string nombreGabinete, long idDocumento, string fileName, string requestId)
        {
            var tempRoot = _uploadPathResolver.GetTempRoot();
            return ReplacementBackupPathBuilder.Build(
                tempRoot,
                nombreGabinete,
                idDocumento,
                fileName,
                requestId,
                DateTime.UtcNow);
        }

        private async Task CleanupConsumedTemporariesAsync(
            string preparedPdfPath,
            IReadOnlyList<PageTemporaryReference> temporalRefs,
            int usuarioId,
            string requestId)
        {
            foreach (var temporal in temporalRefs
                .DistinctBy(x => $"{x.RutaTemporalId}|{x.ArchivoTemporalId}", StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    await _largeUploadService.DeleteCompletedAsync(temporal.RutaTemporalId, temporal.ArchivoTemporalId, usuarioId);
                    _logger.LogInformation(
                        "Temporal pagina PDF anotada eliminado requestId={RequestId} pageNumber={PageNumber} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId}",
                        requestId,
                        temporal.PageNumber,
                        temporal.RutaTemporalId,
                        temporal.ArchivoTemporalId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "No fue posible eliminar temporal consumido de pagina PDF anotada requestId={RequestId} pageNumber={PageNumber} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId}",
                        requestId,
                        temporal.PageNumber,
                        temporal.RutaTemporalId,
                        temporal.ArchivoTemporalId);
                }
            }

            try
            {
                var tempRoot = _uploadPathResolver.GetTempRoot();
                var fullPreparedPath = Path.GetFullPath(preparedPdfPath);
                EnsureUnderRoot(fullPreparedPath, tempRoot);
                var preparedDir = Path.GetDirectoryName(fullPreparedPath);
                if (!string.IsNullOrWhiteSpace(preparedDir))
                {
                    EnsureUnderRoot(preparedDir, tempRoot);
                    if (Directory.Exists(preparedDir))
                    {
                        Directory.Delete(preparedDir, recursive: true);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible eliminar PDF preparado consumido requestId={RequestId} preparedPdfPath={PreparedPdfPath}",
                    requestId,
                    preparedPdfPath);
            }
        }

        private static string? ResolveTargetPdfFile(string finalFolder, long idDocumento)
        {
            var baseName = $"DIG{idDocumento:D8}";
            return Directory.GetFiles(finalFolder, $"{baseName}.*", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        private static async Task<string> ComputeSha256Async(string filePath)
        {
            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var hash = await SHA256.HashDataAsync(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!Path.GetFullPath(fullPath).StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Path traversal detectado");
            }
        }

        private static AppResponses<ReemplazarPaginasPdfAnotadasResponse?> Validation(string field, string message)
        {
            return new AppResponses<ReemplazarPaginasPdfAnotadasResponse?>
            {
                success = false,
                message = "Error de validacion",
                data = null,
                meta = new AppMeta { Status = "validation" },
                errors = [new AppError { Type = "Validation", Field = field, Message = message }]
            };
        }

        private static AppResponses<ReemplazarPaginasPdfAnotadasResponse?> Error(string message, string details)
        {
            return new AppResponses<ReemplazarPaginasPdfAnotadasResponse?>
            {
                success = false,
                message = message,
                data = null,
                meta = new AppMeta { Status = "error" },
                errors = [new AppError { Type = "Exception", Field = "reemplazopdf", Message = details }]
            };
        }

        private sealed record ReplacementTargetResolution(bool Success, string TargetFile, string TipoDocumento, string Field, string Message)
        {
            public static ReplacementTargetResolution Ok(string targetFile, string tipoDocumento) => new(true, targetFile, tipoDocumento, string.Empty, string.Empty);
            public static ReplacementTargetResolution Failure(string field, string message) => new(false, string.Empty, string.Empty, field, message);
        }

        private sealed class ReplacementAuditResult
        {
            public string RutaArchivoFinal { get; init; } = string.Empty;
            public string RutaRespaldo { get; init; } = string.Empty;
            public long TamanoAnteriorBytes { get; init; }
            public long TamanoNuevoBytes { get; init; }
            public string HashAnteriorSha256 { get; init; } = string.Empty;
            public string HashNuevoSha256 { get; init; } = string.Empty;
        }

        private sealed record PageTemporaryReference(
            int PageNumber,
            string RutaTemporalId,
            string ArchivoTemporalId);

        private sealed record SourceValidationAudit(
            bool DocumentHashProvided,
            bool DocumentHashValidated,
            bool PageGeometryValidated,
            bool PageFingerprintValidated);

        private sealed record SourceValidationResult(
            bool Success,
            string Field,
            string Message,
            SourceValidationAudit Audit)
        {
            public static SourceValidationResult Ok(SourceValidationAudit audit) => new(true, string.Empty, string.Empty, audit);
            public static SourceValidationResult Failure(string field, string message) => new(
                false,
                field,
                message,
                new SourceValidationAudit(false, false, false, false));
        }
    }
}
