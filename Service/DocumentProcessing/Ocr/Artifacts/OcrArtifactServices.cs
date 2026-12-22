using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts
{
    public interface IOcrArtifactStore
    {
        Task<OcrArtifactStoreResult> StoreAsync(
            OcrArtifactStoreRequest request,
            CancellationToken cancellationToken = default);

        Task<OcrArtifactManifest> BuildManifestAsync(
            long ocrJobId,
            string operationId,
            string stableSourceId,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);

        Task<OcrArtifactStoreResult> WriteManifestAsync(
            long ocrJobId,
            string operationId,
            string stableSourceId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrTextChunkService
    {
        /// <summary>Fragmenta sin procedencia física; conserva la firma histórica para consumidores existentes.</summary>
        /// <param name="ocrJobId">Trabajo OCR positivo.</param>
        /// <param name="artifactId">Artefacto de texto positivo.</param>
        /// <param name="text">Texto original que conserva offsets globales.</param>
        /// <param name="defaultDbAlias">Alias acreditado del servidor.</param>
        /// <param name="usuario">Actor del trabajo.</param>
        /// <param name="cancellationToken">Cancelación de la fragmentación.</param>
        /// <returns>Conteos de fragmentación o error controlado.</returns>
        /// <remarks>LEG-07: ChunkAsync mantiene el contrato binario existente.</remarks>
        Task<OcrTextChunkResult> ChunkAsync(
            long ocrJobId,
            long artifactId,
            string text,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);

        /// <summary>Conserva la página física cuando existe mapa; implementaciones históricas sin soporte rechazan perder esa metadata.</summary>
        /// <param name="ocrJobId">Trabajo OCR positivo.</param>
        /// <param name="artifactId">Artefacto de texto positivo.</param>
        /// <param name="texto">Texto original concatenado.</param>
        /// <param name="paginas">Tramos acreditados, o null cuando la procedencia es desconocida.</param>
        /// <param name="alias">Alias acreditado del servidor.</param>
        /// <param name="usuario">Actor del trabajo.</param>
        /// <param name="cancelacion">Cancelación de la fragmentación.</param>
        /// <returns>Resultado del chunker; no descarta páginas conocidas en implementaciones antiguas.</returns>
        Task<OcrTextChunkResult> CrearFragmentosPorPaginaAsync(long ocrJobId, long artifactId, string texto,
            IReadOnlyList<TramoPaginaOcr>? paginas, string alias, string usuario, CancellationToken cancelacion = default)
            => paginas is { Count: > 0 }
                ? Task.FromResult(new OcrTextChunkResult { Success = false, ErrorCode = "OCR_CHUNK_PAGE_MAP_UNSUPPORTED", ErrorMessage = "El fragmentador no admite procedencia por página." })
                : ChunkAsync(ocrJobId, artifactId, texto, alias, usuario, cancelacion);
    }

    public interface IOcrPdfaValidator
    {
        Task<OcrPdfaValidationResult> ValidateAsync(
            OcrPdfaValidationRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrRetentionPolicyResolver
    {
        OcrRetentionDecision Resolve(string? retentionPolicy, bool jobSucceeded);
    }

    public interface IOcrPdfDeliveryPolicy
    {
        OcrPdfDeliveryPolicyResult Resolve(
            OcrPdfDeliveryPolicyRequest request,
            IReadOnlyList<OcrArtifactDescriptor> artifacts);
    }

    public sealed class OcrArtifactStore : IOcrArtifactStore
    {
        private readonly IOcrArtifactRepository _artifactRepository;
        private readonly RespuestaHistoricalOcrOptions _options;
        private readonly ILogger<OcrArtifactStore> _logger;

        public OcrArtifactStore(
            IOcrArtifactRepository artifactRepository,
            IOptions<RespuestaHistoricalOcrOptions> options,
            ILogger<OcrArtifactStore> logger)
        {
            _artifactRepository = artifactRepository;
            _options = options?.Value ?? new RespuestaHistoricalOcrOptions();
            _logger = logger;
        }

        public async Task<OcrArtifactStoreResult> StoreAsync(
            OcrArtifactStoreRequest request,
            CancellationToken cancellationToken = default)
        {
            var validationError = ValidateStoreRequest(request);
            if (validationError != null)
            {
                return Fail(validationError.Value.Code, validationError.Value.Message);
            }

            try
            {
                var storageTarget = ResolveStorageTarget(request);
                if (_options.ArtifactStorage.CreateDirectories)
                {
                    Directory.CreateDirectory(storageTarget.DirectoryPath);
                }

                if (request.Content != null)
                {
                    await File.WriteAllTextAsync(storageTarget.FullPath, request.Content, Encoding.UTF8, cancellationToken);
                }
                else
                {
                    File.Copy(request.SourceFilePath, storageTarget.FullPath, overwrite: true);
                }

                var fileInfo = new FileInfo(storageTarget.FullPath);
                var hash = await ComputeSha256Async(storageTarget.FullPath, cancellationToken);
                var createdAt = DateTime.UtcNow;
                var artifact = new OcrArtifact
                {
                    OcrJobId = request.OcrJobId,
                    ArtifactType = request.ArtifactType.Trim(),
                    ArtifactPath = fileInfo.FullName,
                    StorageProvider = ResolveProvider(),
                    StorageRootKey = ResolveRootKey(),
                    RelativePath = storageTarget.RelativePath,
                    ArtifactHash = hash,
                    SizeBytes = checked((ulong)fileInfo.Length),
                    MimeType = request.MimeType,
                    RetentionPolicy = string.IsNullOrWhiteSpace(request.RetentionPolicy)
                        ? "default"
                        : request.RetentionPolicy.Trim(),
                    CreatedAt = createdAt
                };

                var artifactId = await _artifactRepository.CreateArtifactAsync(
                    artifact,
                    request.DefaultDbAlias,
                    string.IsNullOrWhiteSpace(request.Usuario) ? "system" : request.Usuario.Trim());

                var descriptor = ToDescriptor(artifact, artifactId);

                _logger.LogInformation(
                    "ocr_artifact_created operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} artifactType={ArtifactType} storageProvider={StorageProvider} storageRootKey={StorageRootKey} relativePath={RelativePath} hash={ArtifactHash} size={SizeBytes} retentionPolicy={RetentionPolicy}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OcrJobId,
                    descriptor.ArtifactType,
                    descriptor.StorageProvider,
                    descriptor.StorageRootKey,
                    descriptor.RelativePath,
                    descriptor.ArtifactHash,
                    descriptor.SizeBytes,
                    descriptor.RetentionPolicy);

                return new OcrArtifactStoreResult
                {
                    Success = true,
                    Artifact = descriptor
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "OCR artifact registration failed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} artifactType={ArtifactType}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OcrJobId,
                    request.ArtifactType);

                return Fail("OCR_ARTIFACT_STORE_FAILED", "No fue posible registrar el artefacto OCR.");
            }
        }

        public async Task<OcrArtifactManifest> BuildManifestAsync(
            long ocrJobId,
            string operationId,
            string stableSourceId,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            var artifacts = await _artifactRepository.ListByJobAsync(ocrJobId, defaultDbAlias);
            var root = ResolveRootPath();
            var relativeJobDirectory = BuildRelativeJobDirectory(DateTime.UtcNow, "DOCUMENT_PROCESSING", ocrJobId);
            return new OcrArtifactManifest
            {
                OcrJobId = ocrJobId,
                OperationId = operationId,
                StableSourceId = stableSourceId,
                StorageProvider = ResolveProvider(),
                StorageRootKey = ResolveRootKey(),
                RelativePath = ToRelativePath(Path.Combine(relativeJobDirectory, "manifest.json")),
                Artifacts = artifacts.Select(artifact => ToDescriptor(artifact, artifact.Id)).ToList(),
                GeneratedAt = DateTime.UtcNow
            };
        }

        public async Task<OcrArtifactStoreResult> WriteManifestAsync(
            long ocrJobId,
            string operationId,
            string stableSourceId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            if (!_options.ArtifactStorage.WriteManifest)
            {
                return Fail("OCR_MANIFEST_DISABLED", "La escritura de manifest OCR esta deshabilitada.");
            }

            var manifest = await BuildManifestAsync(ocrJobId, operationId, stableSourceId, defaultDbAlias, cancellationToken);
            var payload = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
            return await StoreAsync(new OcrArtifactStoreRequest
            {
                OcrJobId = ocrJobId,
                OperationId = operationId,
                StableSourceId = stableSourceId,
                ArtifactType = OcrArtifactTypes.ArtifactManifest,
                Content = payload,
                FileName = "manifest.json",
                Context = "DOCUMENT_PROCESSING",
                RetentionPolicy = "default",
                MimeType = "application/json",
                DefaultDbAlias = defaultDbAlias,
                Usuario = usuario
            }, cancellationToken);
        }

        private (string DirectoryPath, string FullPath, string RelativePath) ResolveStorageTarget(OcrArtifactStoreRequest request)
        {
            var root = ResolveRootPath();
            var relativeDirectory = BuildRelativeJobDirectory(DateTime.UtcNow, request.Context, request.OcrJobId);
            var fileName = ResolveFileName(request);
            var relativePath = ToRelativePath(Path.Combine(relativeDirectory, fileName));
            var directoryPath = Path.GetFullPath(Path.Combine(root, relativeDirectory));
            if (!directoryPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Ruta de artefacto OCR invalida.");
            }

            return (directoryPath, Path.Combine(directoryPath, fileName), relativePath);
        }

        private string ResolveRootPath()
        {
            var configured = !string.IsNullOrWhiteSpace(_options.ArtifactStorage.RootPath)
                ? _options.ArtifactStorage.RootPath
                : _options.ArtifactsRootPath;
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "DocumentProcessing", "OcrArtifacts")
                : configured.Trim();
            return Path.GetFullPath(root);
        }

        private string ResolveProvider()
        {
            return string.IsNullOrWhiteSpace(_options.ArtifactStorage.Provider)
                ? "FileSystem"
                : _options.ArtifactStorage.Provider.Trim();
        }

        private string ResolveRootKey()
        {
            return string.IsNullOrWhiteSpace(_options.ArtifactStorage.RootKey)
                ? "OCR_ARTIFACTS"
                : _options.ArtifactStorage.RootKey.Trim();
        }

        private string BuildRelativeJobDirectory(DateTime createdAt, string? context, long ocrJobId)
        {
            var basePath = string.IsNullOrWhiteSpace(_options.ArtifactStorage.RelativeBasePath)
                ? "OCR"
                : _options.ArtifactStorage.RelativeBasePath.Trim();
            return Path.Combine(
                basePath,
                createdAt.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
                createdAt.ToString("MM", System.Globalization.CultureInfo.InvariantCulture),
                createdAt.ToString("dd", System.Globalization.CultureInfo.InvariantCulture),
                SanitizeSegment(context, "DOCUMENT_PROCESSING"),
                ocrJobId.ToString("D10", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static string ResolveFileName(OcrArtifactStoreRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.FileName))
            {
                return Path.GetFileName(request.FileName.Trim());
            }

            return request.ArtifactType switch
            {
                var type when string.Equals(type, OcrArtifactTypes.PlainText, StringComparison.OrdinalIgnoreCase) => "plain_text.txt",
                var type when string.Equals(type, OcrArtifactTypes.ArtifactManifest, StringComparison.OrdinalIgnoreCase) => "manifest.json",
                _ => Path.GetFileName(request.SourceFilePath)
            };
        }

        private static string SanitizeSegment(string? value, string fallback)
        {
            var source = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
            var invalid = Path.GetInvalidFileNameChars();
            var chars = source.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray();
            return new string(chars).ToUpperInvariant();
        }

        private static string ToRelativePath(string path)
        {
            return path.Replace('\\', '/');
        }

        private static async Task<string> ComputeSha256Async(
            string path,
            CancellationToken cancellationToken)
        {
            await using var stream = File.OpenRead(path);
            var hash = await SHA256.HashDataAsync(stream, cancellationToken);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        private static OcrArtifactDescriptor ToDescriptor(OcrArtifact artifact, long? artifactId)
        {
            return new OcrArtifactDescriptor
            {
                ArtifactId = artifactId,
                OcrJobId = artifact.OcrJobId,
                ArtifactType = artifact.ArtifactType,
                InternalPath = artifact.ArtifactPath,
                StorageProvider = string.IsNullOrWhiteSpace(artifact.StorageProvider) ? "FileSystem" : artifact.StorageProvider,
                StorageRootKey = string.IsNullOrWhiteSpace(artifact.StorageRootKey) ? "OCR_ARTIFACTS" : artifact.StorageRootKey,
                RelativePath = artifact.RelativePath ?? string.Empty,
                ArtifactHash = artifact.ArtifactHash,
                SizeBytes = artifact.SizeBytes,
                MimeType = artifact.MimeType,
                RetentionPolicy = artifact.RetentionPolicy,
                IsPubliclyAddressable = false,
                CreatedAt = artifact.CreatedAt
            };
        }

        private static (string Code, string Message)? ValidateStoreRequest(OcrArtifactStoreRequest request)
        {
            if (request == null)
            {
                return ("OCR_ARTIFACT_REQUEST_REQUIRED", "La solicitud de artefacto OCR es obligatoria.");
            }

            if (request.OcrJobId <= 0)
            {
                return ("OCR_ARTIFACT_JOB_REQUIRED", "ocrJobId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return ("OCR_ARTIFACT_OPERATION_REQUIRED", "operationId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return ("OCR_ARTIFACT_SOURCE_REQUIRED", "stableSourceId es obligatorio.");
            }

            if (!OcrArtifactTypes.Allowed.Contains(request.ArtifactType))
            {
                return ("OCR_ARTIFACT_TYPE_INVALID", "Tipo de artefacto OCR no permitido.");
            }

            if (request.Content == null && (string.IsNullOrWhiteSpace(request.SourceFilePath) || !File.Exists(request.SourceFilePath)))
            {
                return ("OCR_ARTIFACT_FILE_NOT_FOUND", "El archivo de artefacto OCR no existe.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("OCR_ARTIFACT_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static OcrArtifactStoreResult Fail(string code, string message)
        {
            return new OcrArtifactStoreResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }

    public sealed class OcrTextChunkService : IOcrTextChunkService
    {
        private readonly IOcrTextChunkRepository _repository;
        private readonly RespuestaHistoricalOcrOptions _options;
        private readonly ILogger<OcrTextChunkService> _logger;

        public OcrTextChunkService(
            IOcrTextChunkRepository repository,
            IOptions<RespuestaHistoricalOcrOptions> options,
            ILogger<OcrTextChunkService> logger)
        {
            _repository = repository;
            _options = options?.Value ?? new RespuestaHistoricalOcrOptions();
            _logger = logger;
        }

        /// <summary>Fragmenta sin procedencia física; conserva la firma histórica para consumidores existentes.</summary>
        /// <param name="ocrJobId">Trabajo OCR positivo.</param>
        /// <param name="artifactId">Artefacto de texto positivo.</param>
        /// <param name="text">Texto original que conserva offsets globales.</param>
        /// <param name="defaultDbAlias">Alias acreditado del servidor.</param>
        /// <param name="usuario">Actor del trabajo.</param>
        /// <param name="cancellationToken">Cancelación de la fragmentación.</param>
        /// <returns>Conteos de fragmentación o error controlado.</returns>
        /// <remarks>LEG-07: ChunkAsync mantiene el contrato binario existente.</remarks>
        public Task<OcrTextChunkResult> ChunkAsync(long ocrJobId, long artifactId, string text,
            string defaultDbAlias, string usuario, CancellationToken cancellationToken = default)
            => CrearFragmentosPorPaginaAsync(ocrJobId, artifactId, text, null, defaultDbAlias, usuario, cancellationToken);

        /// <summary>Valida el mapa antes de persistir y divide cada página acreditada sin cruzar sus límites.</summary>
        /// <param name="ocrJobId">Trabajo OCR positivo.</param>
        /// <param name="artifactId">Artefacto persistido positivo.</param>
        /// <param name="texto">Texto original; sus offsets son globales y contados en UTF-16.</param>
        /// <param name="paginas">Mapa completo y ordenado; null o vacío conserva la procedencia desconocida.</param>
        /// <param name="alias">Alias acreditado del servidor.</param>
        /// <param name="usuario">Actor que solicita persistir los chunks.</param>
        /// <param name="cancelacion">Cancelación previa a la escritura.</param>
        /// <returns>Conteos y éxito, o rechazo controlado sin escrituras ante mapa incoherente.</returns>
        public async Task<OcrTextChunkResult> CrearFragmentosPorPaginaAsync(long ocrJobId, long artifactId, string texto,
            IReadOnlyList<TramoPaginaOcr>? paginas, string alias, string usuario, CancellationToken cancelacion = default)
        {
            cancelacion.ThrowIfCancellationRequested();
            if (!_options.TextChunking.Enabled) return new OcrTextChunkResult { Success = true };
            if (ocrJobId <= 0 || artifactId <= 0) return Fail("OCR_CHUNK_REQUEST_INVALID", "ocrJobId y artifactId son obligatorios.");
            var original = texto ?? string.Empty;
            if (!ValidarMapaPaginas(original, paginas)) return Fail("OCR_CHUNK_PAGE_MAP_INVALID", "No se pudo acreditar el mapa de páginas del texto OCR.");
            if (original.Length == 0) return new OcrTextChunkResult { Success = true };
            var chunks = ConstruirFragmentosTexto(ocrJobId, artifactId, original, paginas, cancelacion);
            cancelacion.ThrowIfCancellationRequested();
            await _repository.CreateManyAsync(chunks, alias, usuario);
            _logger.LogInformation("ocr_text_chunks_created ocrJobId={OcrJobId} artifactId={ArtifactId} chunkCount={ChunkCount} coveredCharacters={CoveredCharacters}", ocrJobId, artifactId, chunks.Count, original.Length);
            return new OcrTextChunkResult { Success = true, ChunkCount = chunks.Count, CoveredCharacters = original.Length };
        }

        /// <summary>Exige tramos positivos/ordenados, sin huecos ni solapamientos en el texto capturado; admite páginas físicas vacías.</summary>
        /// <param name="texto">Texto cuyos offsets deben cubrir los tramos.</param>
        /// <param name="paginas">Procedencia acreditada, opcional para compatibilidad histórica.</param>
        /// <returns>True si la procedencia es desconocida o el mapa cubre exactamente el texto.</returns>
        private static bool ValidarMapaPaginas(string texto, IReadOnlyList<TramoPaginaOcr>? paginas)
        {
            if (paginas is null || paginas.Count == 0) return true;
            var fin = 0L; var ultimaPagina = 0;
            foreach (var pagina in paginas)
            {
                if (pagina is null || pagina.NumeroPagina <= ultimaPagina || pagina.InicioCaracter != fin || pagina.LongitudCaracteres < 0) return false;
                fin += pagina.LongitudCaracteres;
                if (fin > texto.Length) return false;
                ultimaPagina = pagina.NumeroPagina;
            }
            return fin == texto.Length;
        }

        /// <summary>Conserva texto/hash/offsets e índice global; el solapamiento se limita a la página acreditada.</summary>
        /// <param name="ocrJobId">Trabajo propietario.</param>
        /// <param name="artifactId">Artefacto propietario del texto.</param>
        /// <param name="texto">Texto íntegro capturado.</param>
        /// <param name="paginas">Mapa ya validado, o null/vacío para el comportamiento histórico.</param>
        /// <param name="cancelacion">Cancelación comprobada en cada fragmento.</param>
        /// <returns>Chunks listos para persistir; páginas vacías no generan chunks ficticios.</returns>
        private IReadOnlyList<OcrTextChunk> ConstruirFragmentosTexto(long ocrJobId, long artifactId, string texto,
            IReadOnlyList<TramoPaginaOcr>? paginas, CancellationToken cancelacion)
        {
            var maximo = Math.Max(1, _options.TextChunking.MaxCharsPerChunk);
            var solapamiento = Math.Max(0, Math.Min(_options.TextChunking.OverlapChars, maximo / 2));
            var tramos = paginas is { Count: > 0 }
                ? paginas.Select(p => (Inicio: p.InicioCaracter, Longitud: p.LongitudCaracteres, Pagina: (int?)p.NumeroPagina)).ToArray()
                : new[] { (Inicio: 0, Longitud: texto.Length, Pagina: (int?)null) };
            var chunks = new List<OcrTextChunk>();
            foreach (var tramo in tramos)
            {
                if (tramo.Pagina.HasValue && string.IsNullOrWhiteSpace(texto.Substring(tramo.Inicio, tramo.Longitud))) continue;
                var inicio = tramo.Inicio; var fin = inicio + tramo.Longitud;
                while (inicio < fin)
                {
                    cancelacion.ThrowIfCancellationRequested();
                    var longitud = Math.Min(maximo, fin - inicio);
                    var valor = texto.Substring(inicio, longitud);
                    chunks.Add(new OcrTextChunk { OcrJobId = ocrJobId, ArtifactId = artifactId, ChunkIndex = chunks.Count,
                        ChunkText = valor, ChunkHash = Sha256Text(valor), CharStart = inicio, CharEnd = inicio + longitud,
                        TokenCount = EstimateTokenCount(valor), PageNumber = tramo.Pagina, CreatedAt = DateTime.UtcNow });
                    if (inicio + longitud >= fin) break;
                    inicio += Math.Max(1, longitud - solapamiento);
                }
            }
            return chunks;
        }

        private static string Sha256Text(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        private static int EstimateTokenCount(string value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? 0
                : value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        }

        private static OcrTextChunkResult Fail(string code, string message)
        {
            return new OcrTextChunkResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }

    public sealed class OcrPdfaValidator : IOcrPdfaValidator
    {
        private readonly ILogger<OcrPdfaValidator> _logger;

        public OcrPdfaValidator(ILogger<OcrPdfaValidator> logger)
        {
            _logger = logger;
        }

        public Task<OcrPdfaValidationResult> ValidateAsync(
            OcrPdfaValidationRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.PdfaPath))
            {
                return Task.FromResult(Fail("OCR_PDFA_REQUEST_REQUIRED", "La ruta interna PDF/A es obligatoria."));
            }

            if (!File.Exists(request.PdfaPath))
            {
                return Task.FromResult(Fail("OCR_PDFA_FILE_NOT_FOUND", "El archivo PDF/A no existe."));
            }

            var result = new OcrPdfaValidationResult
            {
                IsValid = true,
                PdfaVersion = request.PdfaVersion,
                ValidationTool = string.IsNullOrWhiteSpace(request.ValidationTool) ? "file-exists" : request.ValidationTool,
                ReportPath = request.ReportPath
            };

            _logger.LogInformation(
                "ocr_pdfa_ready operationId={OperationId} stableSourceId={StableSourceId} pdfaVersion={PdfaVersion} validationTool={ValidationTool} reportPath={ReportPath}",
                request.OperationId,
                request.StableSourceId,
                result.PdfaVersion,
                result.ValidationTool,
                result.ReportPath);

            return Task.FromResult(result);
        }

        private static OcrPdfaValidationResult Fail(string code, string message)
        {
            return new OcrPdfaValidationResult
            {
                IsValid = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }

    public sealed class OcrRetentionPolicyResolver : IOcrRetentionPolicyResolver
    {
        public OcrRetentionDecision Resolve(string? retentionPolicy, bool jobSucceeded)
        {
            var policy = string.IsNullOrWhiteSpace(retentionPolicy)
                ? "default"
                : retentionPolicy.Trim().ToLowerInvariant();

            return policy switch
            {
                "success_minimal" when jobSucceeded => new OcrRetentionDecision
                {
                    RetentionPolicy = policy,
                    KeepOcrPdf = true,
                    KeepPdfaPdf = true,
                    KeepPlainText = false,
                    KeepQualityReport = false,
                    KeepStdoutLog = false,
                    KeepStderrLog = false,
                    KeepTemporaryFiles = false,
                    Reason = "Conserva solo entregables finales y manifiesto en exito."
                },
                "failure_diagnostic" when !jobSucceeded => new OcrRetentionDecision
                {
                    RetentionPolicy = policy,
                    KeepOcrPdf = true,
                    KeepPdfaPdf = true,
                    KeepPlainText = true,
                    KeepQualityReport = true,
                    KeepStdoutLog = true,
                    KeepStderrLog = true,
                    KeepTemporaryFiles = false,
                    Reason = "Conserva diagnosticos para investigacion de fallo."
                },
                "audit_full" => new OcrRetentionDecision
                {
                    RetentionPolicy = policy,
                    KeepOcrPdf = true,
                    KeepPdfaPdf = true,
                    KeepPlainText = true,
                    KeepQualityReport = true,
                    KeepStdoutLog = true,
                    KeepStderrLog = true,
                    KeepTemporaryFiles = true,
                    Reason = "Conserva todos los artefactos por auditoria."
                },
                _ => new OcrRetentionDecision
                {
                    RetentionPolicy = "default",
                    KeepOcrPdf = true,
                    KeepPdfaPdf = true,
                    KeepPlainText = true,
                    KeepQualityReport = true,
                    KeepStdoutLog = !jobSucceeded,
                    KeepStderrLog = !jobSucceeded,
                    KeepTemporaryFiles = false,
                    Reason = "Politica default conserva principales y logs solo ante fallo."
                }
            };
        }
    }

    public sealed class OcrPdfDeliveryPolicy : IOcrPdfDeliveryPolicy
    {
        private readonly ILogger<OcrPdfDeliveryPolicy> _logger;

        public OcrPdfDeliveryPolicy(ILogger<OcrPdfDeliveryPolicy> logger)
        {
            _logger = logger;
        }

        public OcrPdfDeliveryPolicyResult Resolve(
            OcrPdfDeliveryPolicyRequest request,
            IReadOnlyList<OcrArtifactDescriptor> artifacts)
        {
            if (request == null)
            {
                return new OcrPdfDeliveryPolicyResult
                {
                    Status = "failed",
                    ErrorCode = "OCR_DELIVERY_REQUEST_REQUIRED"
                };
            }

            var currentArtifacts = artifacts ?? Array.Empty<OcrArtifactDescriptor>();
            var pdfaRequested = string.Equals(request.OutputPdfMode, "pdfa", StringComparison.OrdinalIgnoreCase);
            if (!pdfaRequested)
            {
                return Ready("ready", false, false, currentArtifacts);
            }

            _logger.LogInformation(
                "ocr_pdfa_requested operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} pdfaVersion={PdfaVersion} validatePdfa={ValidatePdfa}",
                request.OperationId,
                request.StableSourceId,
                request.OcrJobId,
                request.PdfaVersion,
                request.ValidatePdfa);

            var pdfaReady = currentArtifacts.Any(a => string.Equals(a.ArtifactType, OcrArtifactTypes.PdfaPdf, StringComparison.OrdinalIgnoreCase))
                && (!request.ValidatePdfa || request.PdfaValidation?.IsValid == true);

            if (pdfaReady)
            {
                return Ready("pdfa_ready", true, true, currentArtifacts);
            }

            _logger.LogWarning(
                "ocr_pdfa_validation_failed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} action={Action} errorCode={ErrorCode}",
                request.OperationId,
                request.StableSourceId,
                request.OcrJobId,
                request.PdfaFailureAction,
                request.PdfaValidation?.ErrorCode);

            return NormalizeAction(request.PdfaFailureAction) switch
            {
                OcrPdfaFailureActions.FailJob => new OcrPdfDeliveryPolicyResult
                {
                    Status = "failed",
                    PdfaRequested = true,
                    PdfaReady = false,
                    ErrorCode = "OCR_PDFA_VALIDATION_FAILED",
                    Artifacts = currentArtifacts
                },
                OcrPdfaFailureActions.KeepTextOnly => new OcrPdfDeliveryPolicyResult
                {
                    Status = "text_only",
                    PdfaRequested = true,
                    PdfaReady = false,
                    HasAlert = true,
                    AlertCode = "pdfa_validation_failed",
                    Artifacts = currentArtifacts
                        .Where(a => string.Equals(a.ArtifactType, OcrArtifactTypes.PlainText, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(a.ArtifactType, OcrArtifactTypes.QualityReport, StringComparison.OrdinalIgnoreCase))
                        .ToList()
                },
                _ => new OcrPdfDeliveryPolicyResult
                {
                    Status = "ready_with_alert",
                    PdfaRequested = true,
                    PdfaReady = false,
                    HasAlert = true,
                    AlertCode = "pdfa_validation_failed",
                    Artifacts = currentArtifacts
                }
            };
        }

        private static OcrPdfDeliveryPolicyResult Ready(
            string status,
            bool pdfaRequested,
            bool pdfaReady,
            IReadOnlyList<OcrArtifactDescriptor> artifacts)
        {
            return new OcrPdfDeliveryPolicyResult
            {
                Status = status,
                PdfaRequested = pdfaRequested,
                PdfaReady = pdfaReady,
                Artifacts = artifacts
            };
        }

        private static string NormalizeAction(string? action)
        {
            return string.IsNullOrWhiteSpace(action)
                ? OcrPdfaFailureActions.DeliverPdfWithAlert
                : action.Trim().ToLowerInvariant();
        }
    }
}
