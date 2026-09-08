using System.Security.Cryptography;
using System.Text;
using MiApp.Models.Models.DocumentProcessing.Office;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Office.Artifacts
{
    public interface IOfficeArtifactStore
    {
        Task<OfficeArtifactStoreResult> StoreAsync(
            OfficeArtifactStoreRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeTextChunkService
    {
        Task<OfficeTextChunkResult> ChunkAsync(
            long officeJobId,
            long artifactId,
            string text,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeRetentionPolicyResolver
    {
        OfficeRetentionDecision Resolve(OfficeRetentionPolicyRequest request);
    }

    public sealed class OfficeArtifactStore : IOfficeArtifactStore
    {
        private readonly IOfficeArtifactRepository _artifactRepository;
        private readonly RespuestaHistoricalOfficeExtractionOptions _options;
        private readonly ILogger<OfficeArtifactStore> _logger;

        public OfficeArtifactStore(
            IOfficeArtifactRepository artifactRepository,
            IOptions<RespuestaHistoricalOfficeExtractionOptions> options,
            ILogger<OfficeArtifactStore> logger)
        {
            _artifactRepository = artifactRepository;
            _options = options?.Value ?? new RespuestaHistoricalOfficeExtractionOptions();
            _logger = logger;
        }

        public async Task<OfficeArtifactStoreResult> StoreAsync(
            OfficeArtifactStoreRequest request,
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
                var createdAt = DateTime.UtcNow;
                var artifact = new OfficeArtifact
                {
                    OfficeJobId = request.OfficeJobId,
                    ArtifactType = request.ArtifactType.Trim(),
                    ArtifactPath = fileInfo.FullName,
                    StorageProvider = ResolveProvider(),
                    StorageRootKey = ResolveRootKey(),
                    RelativePath = storageTarget.RelativePath,
                    ArtifactHash = await ComputeSha256Async(storageTarget.FullPath, cancellationToken),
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

                _logger.LogInformation(
                    "office_artifact_created operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} artifactType={ArtifactType} storageProvider={StorageProvider} storageRootKey={StorageRootKey} relativePath={RelativePath} hash={ArtifactHash} size={SizeBytes} retentionPolicy={RetentionPolicy}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    artifact.ArtifactType,
                    artifact.StorageProvider,
                    artifact.StorageRootKey,
                    artifact.RelativePath,
                    artifact.ArtifactHash,
                    artifact.SizeBytes,
                    artifact.RetentionPolicy);

                return new OfficeArtifactStoreResult
                {
                    Success = true,
                    Artifact = ToDescriptor(artifact, artifactId)
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Office artifact registration failed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} artifactType={ArtifactType}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    request.ArtifactType);

                return Fail("OFFICE_ARTIFACT_STORE_FAILED", "No fue posible registrar el artefacto Office.");
            }
        }

        private (string DirectoryPath, string FullPath, string RelativePath) ResolveStorageTarget(
            OfficeArtifactStoreRequest request)
        {
            var root = ResolveRootPath();
            var relativeDirectory = BuildRelativeJobDirectory(DateTime.UtcNow, request.Context, request.OfficeJobId);
            var fileName = ResolveFileName(request);
            var relativePath = ToRelativePath(Path.Combine(relativeDirectory, fileName));
            var directoryPath = Path.GetFullPath(Path.Combine(root, relativeDirectory));
            if (!directoryPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Ruta de artefacto Office invalida.");
            }

            return (directoryPath, Path.Combine(directoryPath, fileName), relativePath);
        }

        private string ResolveRootPath()
        {
            var configured = !string.IsNullOrWhiteSpace(_options.ArtifactStorage.RootPath)
                ? _options.ArtifactStorage.RootPath
                : _options.ArtifactsRoot;
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "DocumentProcessing", "OfficeArtifacts")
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
                ? "OFFICE_ARTIFACTS"
                : _options.ArtifactStorage.RootKey.Trim();
        }

        private string BuildRelativeJobDirectory(DateTime createdAt, string? context, long officeJobId)
        {
            var basePath = string.IsNullOrWhiteSpace(_options.ArtifactStorage.RelativeBasePath)
                ? "OFFICE"
                : _options.ArtifactStorage.RelativeBasePath.Trim();
            return Path.Combine(
                basePath,
                createdAt.ToString("yyyy", System.Globalization.CultureInfo.InvariantCulture),
                createdAt.ToString("MM", System.Globalization.CultureInfo.InvariantCulture),
                createdAt.ToString("dd", System.Globalization.CultureInfo.InvariantCulture),
                SanitizeSegment(context, "DOCUMENT_PROCESSING"),
                officeJobId.ToString("D10", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static string ResolveFileName(OfficeArtifactStoreRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.FileName))
            {
                return Path.GetFileName(request.FileName.Trim());
            }

            return request.ArtifactType switch
            {
                var type when string.Equals(type, OfficeArtifactTypes.PlainText, StringComparison.OrdinalIgnoreCase) => "plain_text.txt",
                var type when string.Equals(type, OfficeArtifactTypes.ConversionManifest, StringComparison.OrdinalIgnoreCase) => "manifest.json",
                var type when string.Equals(type, OfficeArtifactTypes.ConversionStdoutLog, StringComparison.OrdinalIgnoreCase) => "stdout.log",
                var type when string.Equals(type, OfficeArtifactTypes.ConversionStderrLog, StringComparison.OrdinalIgnoreCase) => "stderr.log",
                var type when string.Equals(type, OfficeArtifactTypes.FailureLog, StringComparison.OrdinalIgnoreCase) => "failure.log",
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

        private static OfficeArtifactDescriptor ToDescriptor(OfficeArtifact artifact, long? artifactId)
        {
            return new OfficeArtifactDescriptor
            {
                ArtifactId = artifactId,
                OfficeJobId = artifact.OfficeJobId,
                ArtifactType = artifact.ArtifactType,
                InternalPath = artifact.ArtifactPath,
                StorageProvider = string.IsNullOrWhiteSpace(artifact.StorageProvider) ? "FileSystem" : artifact.StorageProvider,
                StorageRootKey = string.IsNullOrWhiteSpace(artifact.StorageRootKey) ? "OFFICE_ARTIFACTS" : artifact.StorageRootKey,
                RelativePath = artifact.RelativePath ?? string.Empty,
                ArtifactHash = artifact.ArtifactHash,
                SizeBytes = artifact.SizeBytes,
                MimeType = artifact.MimeType,
                RetentionPolicy = artifact.RetentionPolicy,
                IsPubliclyAddressable = false,
                CreatedAt = artifact.CreatedAt
            };
        }

        private static (string Code, string Message)? ValidateStoreRequest(OfficeArtifactStoreRequest request)
        {
            if (request == null)
            {
                return ("OFFICE_ARTIFACT_REQUEST_REQUIRED", "La solicitud de artefacto Office es obligatoria.");
            }

            if (request.OfficeJobId <= 0)
            {
                return ("OFFICE_ARTIFACT_JOB_REQUIRED", "officeJobId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return ("OFFICE_ARTIFACT_OPERATION_REQUIRED", "operationId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return ("OFFICE_ARTIFACT_SOURCE_REQUIRED", "stableSourceId es obligatorio.");
            }

            if (!OfficeArtifactTypes.Allowed.Contains(request.ArtifactType))
            {
                return ("OFFICE_ARTIFACT_TYPE_INVALID", "Tipo de artefacto Office no permitido.");
            }

            if (request.Content == null && (string.IsNullOrWhiteSpace(request.SourceFilePath) || !File.Exists(request.SourceFilePath)))
            {
                return ("OFFICE_ARTIFACT_FILE_NOT_FOUND", "El archivo de artefacto Office no existe.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("OFFICE_ARTIFACT_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static OfficeArtifactStoreResult Fail(string code, string message)
        {
            return new OfficeArtifactStoreResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }

    public sealed class OfficeTextChunkService : IOfficeTextChunkService
    {
        private readonly IOfficeTextChunkRepository _repository;
        private readonly RespuestaHistoricalOfficeExtractionOptions _options;
        private readonly ILogger<OfficeTextChunkService> _logger;

        public OfficeTextChunkService(
            IOfficeTextChunkRepository repository,
            IOptions<RespuestaHistoricalOfficeExtractionOptions> options,
            ILogger<OfficeTextChunkService> logger)
        {
            _repository = repository;
            _options = options?.Value ?? new RespuestaHistoricalOfficeExtractionOptions();
            _logger = logger;
        }

        public async Task<OfficeTextChunkResult> ChunkAsync(
            long officeJobId,
            long artifactId,
            string text,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            if (!_options.TextChunking.Enabled)
            {
                return new OfficeTextChunkResult { Success = true };
            }

            if (officeJobId <= 0 || artifactId <= 0)
            {
                return Fail("OFFICE_CHUNK_REQUEST_INVALID", "officeJobId y artifactId son obligatorios.");
            }

            var source = text ?? string.Empty;
            if (source.Length == 0)
            {
                return new OfficeTextChunkResult { Success = true };
            }

            var chunks = BuildChunks(officeJobId, artifactId, source);
            await _repository.CreateManyAsync(chunks, defaultDbAlias, usuario);

            _logger.LogInformation(
                "office_text_chunks_created officeJobId={OfficeJobId} artifactId={ArtifactId} chunkCount={ChunkCount} coveredCharacters={CoveredCharacters}",
                officeJobId,
                artifactId,
                chunks.Count,
                source.Length);

            return new OfficeTextChunkResult
            {
                Success = true,
                ChunkCount = chunks.Count,
                CoveredCharacters = source.Length
            };
        }

        private IReadOnlyList<OfficeTextChunk> BuildChunks(long officeJobId, long artifactId, string text)
        {
            var maxChars = Math.Max(1, _options.TextChunking.MaxCharsPerChunk);
            var overlap = Math.Max(0, Math.Min(_options.TextChunking.OverlapChars, maxChars / 2));
            var chunks = new List<OfficeTextChunk>();
            var index = 0;
            var start = 0;
            while (start < text.Length)
            {
                var length = Math.Min(maxChars, text.Length - start);
                var value = text.Substring(start, length);
                chunks.Add(new OfficeTextChunk
                {
                    OfficeJobId = officeJobId,
                    ArtifactId = artifactId,
                    ChunkIndex = index++,
                    ChunkText = value,
                    ChunkHash = Sha256Text(value),
                    CharStart = start,
                    CharEnd = start + length,
                    TokenCount = EstimateTokenCount(value),
                    CreatedAt = DateTime.UtcNow
                });

                if (start + length >= text.Length)
                {
                    break;
                }

                start += Math.Max(1, length - overlap);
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

        private static OfficeTextChunkResult Fail(string code, string message)
        {
            return new OfficeTextChunkResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }

    public sealed class OfficeRetentionPolicyResolver : IOfficeRetentionPolicyResolver
    {
        public OfficeRetentionDecision Resolve(OfficeRetentionPolicyRequest request)
        {
            var createdAt = request.CreatedAt == default ? DateTime.UtcNow : request.CreatedAt;
            var artifactPolicy = Normalize(request.ArtifactPolicy, "default");
            var retentionPolicy = Normalize(request.RetentionPolicy, artifactPolicy);
            var failureArtifact = request.IsFailureArtifact
                || string.Equals(request.ArtifactType, OfficeArtifactTypes.FailureLog, StringComparison.OrdinalIgnoreCase)
                || string.Equals(request.ArtifactType, OfficeArtifactTypes.ConversionStderrLog, StringComparison.OrdinalIgnoreCase);

            if (failureArtifact)
            {
                return new OfficeRetentionDecision
                {
                    EffectiveRetentionPolicy = retentionPolicy == "success_minimal" ? "failure_diagnostic" : retentionPolicy,
                    IsTemporary = false,
                    ExpiresAt = null,
                    PreserveFailureLogs = true
                };
            }

            return retentionPolicy switch
            {
                "temporary_7d" => new OfficeRetentionDecision
                {
                    EffectiveRetentionPolicy = retentionPolicy,
                    IsTemporary = true,
                    ExpiresAt = createdAt.AddDays(7),
                    PreserveFailureLogs = false
                },
                "success_minimal" => new OfficeRetentionDecision
                {
                    EffectiveRetentionPolicy = retentionPolicy,
                    IsTemporary = false,
                    ExpiresAt = null,
                    PreserveFailureLogs = false
                },
                "audit_full" => new OfficeRetentionDecision
                {
                    EffectiveRetentionPolicy = retentionPolicy,
                    IsTemporary = false,
                    ExpiresAt = null,
                    PreserveFailureLogs = true
                },
                _ => new OfficeRetentionDecision
                {
                    EffectiveRetentionPolicy = "default",
                    IsTemporary = false,
                    ExpiresAt = null,
                    PreserveFailureLogs = false
                }
            };
        }

        private static string Normalize(string? value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value)
                ? fallback
                : value.Trim().ToLowerInvariant();
        }
    }
}
