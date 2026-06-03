using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Common.Audit;
using MiApp.Models.Models.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Repository.Repositorio.GestorDocumental.Common.Audit;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Services.Service.GestorDocumental.Documentos.FirmaElectronica;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ReemplazoPdf
{
    public interface IReemplazoPdfService
    {
        Task<AppResponses<ReemplazarDocumentoPdfResponse?>> ExecuteAsync(
            ReemplazarDocumentoPdfRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null);
    }

    public sealed class ReemplazoPdfService : IReemplazoPdfService
    {
        private readonly IStorageLargeUploadService _largeUploadService;
        private readonly IStorageUploadPathResolver _uploadPathResolver;
        private readonly IStoragePathResolver _storagePathResolver;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IFirmaElectronicaDocumentoService _firmaElectronicaDocumentoService;
        private readonly IReemplazoPdfStorageReplacementExecutor _storageReplacementExecutor;
        private readonly ILogger<ReemplazoPdfService> _logger;

        public ReemplazoPdfService(
            IStorageLargeUploadService largeUploadService,
            IStorageUploadPathResolver uploadPathResolver,
            IStoragePathResolver storagePathResolver,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IFirmaElectronicaDocumentoService firmaElectronicaDocumentoService,
            IReemplazoPdfStorageReplacementExecutor storageReplacementExecutor,
            ILogger<ReemplazoPdfService> logger)
        {
            _largeUploadService = largeUploadService;
            _uploadPathResolver = uploadPathResolver;
            _storagePathResolver = storagePathResolver;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _locationRepository = locationRepository;
            _firmaElectronicaDocumentoService = firmaElectronicaDocumentoService;
            _storageReplacementExecutor = storageReplacementExecutor;
            _logger = logger;
        }

        public async Task<AppResponses<ReemplazarDocumentoPdfResponse?>> ExecuteAsync(
            ReemplazarDocumentoPdfRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null)
        {
            var requestId = Guid.NewGuid().ToString("N");

            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "Alias requerido");
                }

                if (string.IsNullOrWhiteSpace(usuario))
                {
                    return Validation("usuario", "Usuario requerido");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioId", "UsuarioId inválido");
                }

                if (string.IsNullOrWhiteSpace(request.NombreGabinete))
                {
                    return Validation("nombreGabinete", "NombreGabinete requerido");
                }

                if (request.IdDocumento <= 0)
                {
                    return Validation("idDocumento", "IdDocumento inválido");
                }

                if (string.IsNullOrWhiteSpace(request.RutaTemporalId))
                {
                    return Validation("rutaTemporalId", "RutaTemporalId requerido");
                }

                if (string.IsNullOrWhiteSpace(request.ArchivoTemporalId))
                {
                    return Validation("archivoTemporalId", "ArchivoTemporalId requerido");
                }

                if (request.IdTareaWorkflow.HasValue && request.IdTareaWorkflow.Value < 0)
                {
                    return Validation("idTareaWorkflow", "IdTareaWorkflow inválido");
                }

                if (request.IdRutaWorkflow.HasValue && request.IdRutaWorkflow.Value < 0)
                {
                    return Validation("idRutaWorkflow", "IdRutaWorkflow inválido");
                }

                var moduloRegistro = AuditModuleCatalog.Docuarchi;
                if (!string.IsNullOrWhiteSpace(request.ModuloRegistro))
                {
                    if (!AuditModuleCatalog.TryNormalize(request.ModuloRegistro, out moduloRegistro))
                    {
                        _logger.LogWarning(
                            "Reemplazo PDF ModuloRegistro invalido requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} moduloRegistroOriginal={ModuloRegistroOriginal}",
                            requestId,
                            request.NombreGabinete,
                            request.IdDocumento,
                            request.ModuloRegistro);

                        return Validation("ModuloRegistro", "ModuloRegistro invalido");
                    }
                }

                var nombreGabinete = request.NombreGabinete.Trim();
                await _largeUploadService.EnsureCompletedAsync(
                    request.RutaTemporalId.Trim(),
                    [request.ArchivoTemporalId.Trim()],
                    usuarioId);

                var archivoTemporalPath = _uploadPathResolver.GetFinalFilePath(
                    request.RutaTemporalId.Trim(),
                    request.ArchivoTemporalId.Trim());

                if (!File.Exists(archivoTemporalPath))
                {
                    return Validation("archivoTemporalId", "Archivo temporal no existe");
                }

                if (!string.Equals(Path.GetExtension(archivoTemporalPath), ".pdf", StringComparison.OrdinalIgnoreCase))
                {
                    return Validation("archivoTemporalId", "El archivo temporal debe ser PDF");
                }

                var location = await _locationRepository.GetLocationByIdAsync(
                    nombreGabinete,
                    request.IdDocumento,
                    defaultDbAlias.Trim());
                if (location == null)
                {
                    return Validation("idDocumento", "No existe documento en el gabinete");
                }

                var firmaResult = await _firmaElectronicaDocumentoService.GetFirmaElectronicaDocumentoAsync(
                    request.IdDocumento,
                    nombreGabinete,
                    defaultDbAlias.Trim());

                if (!firmaResult.success)
                {
                    _logger.LogError(
                        "Reemplazo PDF no pudo validar firma electronica requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} usuario={Usuario}",
                        requestId,
                        nombreGabinete,
                        request.IdDocumento,
                        usuario);

                    return Validation("idDocumento", "No fue posible validar firma electronica del documento");
                }

                if (firmaResult.data?.FirmadoElectronico == true)
                {
                    _logger.LogWarning(
                        "Reemplazo PDF bloqueado por firma electronica requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento} usuario={Usuario} idCertificado={IdCertificado}",
                        requestId,
                        nombreGabinete,
                        request.IdDocumento,
                        usuario,
                        firmaResult.data.IdCertificado);

                    return Validation("idDocumento", "No se permite reemplazar un documento firmado digitalmente");
                }

                var route = await _routeRepository.GetRouteAsync(nombreGabinete, defaultDbAlias.Trim());
                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    return Validation("nombreGabinete", "No existe ruta de almacenamiento para el gabinete");
                }

                var folder = _folderPolicy.ResolveFolder(
                    route.RutaAlmacenamiento,
                    nombreGabinete,
                    location.Disco,
                    location.Carpeta);
                var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                var finalFolder = _storagePathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);

                if (!Directory.Exists(finalFolder))
                {
                    return Validation("storage", $"No existe carpeta física del documento: {finalFolder}");
                }

                var targetFile = ResolveTargetPdfFile(finalFolder, request.IdDocumento);
                if (targetFile == null)
                {
                    return Validation("storage", "No se encontró archivo final DIG del documento");
                }

                var replacement = await _storageReplacementExecutor.ExecuteAsync(
                    new ReemplazoPdfStorageReplacementCommand
                    {
                        TargetFile = targetFile,
                        ReplacementPdfPath = archivoTemporalPath,
                        NombreGabinete = nombreGabinete,
                        IdDocumento = request.IdDocumento,
                        RequestId = requestId,
                        DefaultDbAlias = defaultDbAlias.Trim(),
                        OperationName = "REEMPLAZO_DOCUMENTO_PDF",
                        HashMismatchMessage = "Hash del archivo reemplazado no coincide con el temporal",
                        BuildLogEntry = result =>
                        {
                            var camposJson = JsonSerializer.Serialize(new
                            {
                                idDocumento = request.IdDocumento,
                                rutaTemporalId = request.RutaTemporalId.Trim(),
                                archivoTemporalId = request.ArchivoTemporalId.Trim(),
                                rutaArchivoOriginal = result.RutaArchivoFinal,
                                rutaRespaldo = result.RutaRespaldo,
                                hashAnterior = result.HashAnteriorSha256,
                                hashNuevo = result.HashNuevoSha256,
                                tamanoAnterior = result.TamanoAnteriorBytes,
                                tamanoNuevo = result.TamanoNuevoBytes,
                                motivo = request.Motivo?.Trim()
                            });

                            return new LogDocuarchiEntryModel
                            {
                                IdTran = request.IdDocumento,
                                DescOp = string.IsNullOrWhiteSpace(request.DescOp)
                                    ? "REEMPLAZO_PDF_STORAGE_ENGINE"
                                    : request.DescOp.Trim(),
                                UserOper = usuario.Trim(),
                                DateTrans = DateTime.UtcNow.Date,
                                RutDocu = result.RutaArchivoFinal,
                                ModuloRegistro = moduloRegistro,
                                Gabinete = nombreGabinete,
                                Campos = camposJson,
                                IpTrans = ipTrans ?? string.Empty,
                                HoraRegistro = DateTime.UtcNow.ToString("HH:mm:ss"),
                                Radicado = string.IsNullOrWhiteSpace(request.Radicado)
                                    ? null
                                    : request.Radicado.Trim(),
                                IdTareaWorkflow = request.IdTareaWorkflow ?? 0,
                                IdRutaWorkflow = request.IdRutaWorkflow ?? 0,
                                UserPropietario = usuario.Trim(),
                                TipologiaDocumental = string.IsNullOrWhiteSpace(request.TipologiaDocumental)
                                    ? location.TipoDocumento
                                    : request.TipologiaDocumental.Trim()
                            };
                        }
                    });

                await CleanupConsumedTemporaryAsync(request.RutaTemporalId, request.ArchivoTemporalId, usuarioId, requestId);

                var response = new ReemplazarDocumentoPdfResponse
                {
                    IdDocumento = request.IdDocumento,
                    NombreGabinete = nombreGabinete,
                    RutaArchivoFinal = replacement.RutaArchivoFinal,
                    RutaRespaldo = replacement.RutaRespaldo,
                    TamanoAnteriorBytes = replacement.TamanoAnteriorBytes,
                    TamanoNuevoBytes = replacement.TamanoNuevoBytes,
                    HashAnteriorSha256 = replacement.HashAnteriorSha256,
                    HashNuevoSha256 = replacement.HashNuevoSha256,
                    RequestId = requestId
                };

                _logger.LogInformation(
                    "Reemplazo PDF completado requestId={RequestId} gabinete={Gabinete} idDocumento={IdDocumento}",
                    requestId,
                    nombreGabinete,
                    request.IdDocumento);

                return new AppResponses<ReemplazarDocumentoPdfResponse?>
                {
                    success = true,
                    message = "OK",
                    data = response,
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (InvalidOperationException ex)
            {
                return Validation("storage", ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error reemplazando PDF requestId={RequestId}", requestId);
                return Error("Error reemplazando documento PDF", ex.Message);
            }
        }

        private string BuildBackupPath(string nombreGabinete, long idDocumento, string fileName, string requestId)
        {
            try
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
            catch (Exception ex)
            {
                throw new InvalidOperationException($"BuildBackupPath error: {ex.Message}", ex);
            }
        }

        private async Task CleanupConsumedTemporaryAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId, string requestId)
        {
            try
            {
                await _largeUploadService.DeleteCompletedAsync(rutaTemporalId.Trim(), archivoTemporalId.Trim(), usuarioId);
                _logger.LogInformation(
                    "Temporal reemplazo PDF eliminado requestId={RequestId} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId}",
                    requestId,
                    rutaTemporalId,
                    archivoTemporalId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible eliminar temporal consumido de reemplazo PDF requestId={RequestId} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId}",
                    requestId,
                    rutaTemporalId,
                    archivoTemporalId);
            }
        }

        private static string? ResolveTargetPdfFile(string finalFolder, long idDocumento)
        {
            try
            {
                var baseName = $"DIG{idDocumento:D8}";
                var files = Directory.GetFiles(finalFolder, $"{baseName}.*", SearchOption.TopDirectoryOnly);
                if (files.Length == 0)
                {
                    return null;
                }

                return files
                    .OrderByDescending(f => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase))
                    .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .FirstOrDefault();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"ResolveTargetPdfFile error: {ex.Message}", ex);
            }
        }

        private static async Task<string> ComputeSha256Async(string filePath)
        {
            try
            {
                await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var hash = await SHA256.HashDataAsync(stream);
                return Convert.ToHexString(hash).ToLowerInvariant();
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"ComputeSha256Async error: {ex.Message}", ex);
            }
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            try
            {
                var normalizedRoot = Path.GetFullPath(rootPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("Path traversal detectado en respaldo de reemplazo");
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"EnsureUnderRoot error: {ex.Message}", ex);
            }
        }

        private static AppResponses<ReemplazarDocumentoPdfResponse?> Validation(string field, string message)
        {
            try
            {
                return new AppResponses<ReemplazarDocumentoPdfResponse?>
                {
                    success = false,
                    message = "Error de validacion",
                    data = null,
                    meta = new AppMeta { Status = "validation" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Field = field,
                            Message = message
                        }
                    ]
                };
            }
            catch
            {
                return new AppResponses<ReemplazarDocumentoPdfResponse?>
                {
                    success = false,
                    message = "Error de validacion",
                    data = null,
                    meta = new AppMeta { Status = "validation" },
                    errors = []
                };
            }
        }

        private static AppResponses<ReemplazarDocumentoPdfResponse?> Error(string message, string details)
        {
            try
            {
                return new AppResponses<ReemplazarDocumentoPdfResponse?>
                {
                    success = false,
                    message = message,
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "storage",
                            Message = details
                        }
                    ]
                };
            }
            catch
            {
                return new AppResponses<ReemplazarDocumentoPdfResponse?>
                {
                    success = false,
                    message = "Error",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors = []
                };
            }
        }
    }
}

