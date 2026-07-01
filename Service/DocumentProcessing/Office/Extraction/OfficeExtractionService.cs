using System.Diagnostics;
using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Office;
using MiApp.Models.Models.DocumentProcessing.Office;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Artifacts;
using MiApp.Services.Service.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Quality;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Office.Extraction
{
    public interface IOfficeExtractionService
    {
        Task<OfficeExtractionResult> ExtractAsync(
            OfficeExtractionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeExtractionService : IOfficeExtractionService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private readonly IOfficeConfigurationResolver _configurationResolver;
        private readonly IOfficeJobRepository _jobRepository;
        private readonly IOfficeTextExtractor _textExtractor;
        private readonly IOfficeTextQualityEvaluator _qualityEvaluator;
        private readonly IOfficeArtifactStore _artifactStore;
        private readonly IOfficeTextChunkService _chunkService;
        private readonly ILogger<OfficeExtractionService> _logger;

        public OfficeExtractionService(
            IOfficeConfigurationResolver configurationResolver,
            IOfficeJobRepository jobRepository,
            IOfficeTextExtractor textExtractor,
            IOfficeTextQualityEvaluator qualityEvaluator,
            IOfficeArtifactStore artifactStore,
            IOfficeTextChunkService chunkService,
            ILogger<OfficeExtractionService> logger)
        {
            _configurationResolver = configurationResolver;
            _jobRepository = jobRepository;
            _textExtractor = textExtractor;
            _qualityEvaluator = qualityEvaluator;
            _artifactStore = artifactStore;
            _chunkService = chunkService;
            _logger = logger;
        }

        public async Task<OfficeExtractionResult> ExtractAsync(
            OfficeExtractionRequest request,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            var validationError = ValidateRequest(request);
            if (validationError != null)
            {
                return Fail(request, null, validationError.Value.Status, validationError.Value.Code, validationError.Value.Message, stopwatch);
            }

            var extension = NormalizeExtension(request.FileExtension);
            var usuario = string.IsNullOrWhiteSpace(request.Usuario)
                ? (request.UsuarioId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "system")
                : request.Usuario.Trim();

            OfficeJob? job = null;
            try
            {
                var resolved = await _configurationResolver.ResolveAsync(new ResolveOfficeConfigurationRequestDto
                {
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    FileExtension = extension,
                    RequestedProfileKey = request.RequestedProfileKey,
                    FileSizeBytes = request.InputFileSizeBytes,
                    DefaultDbAlias = request.DefaultDbAlias,
                    Metadata = request.Metadata
                }, cancellationToken);

                if (!resolved.Success || resolved.Snapshot == null)
                {
                    return Fail(request, null, OfficeJobStatuses.Failed, resolved.ErrorCode ?? OfficeErrorCodes.ProfileNotFound, resolved.UserMessage ?? "Perfil Office no disponible.", stopwatch);
                }

                job = await CreateAndStartJobAsync(request, extension, resolved, usuario);
                var extraction = await _textExtractor.ExtractAsync(new OfficeTextExtractionRequest
                {
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    RequestId = request.RequestId ?? string.Empty,
                    FilePath = request.InputFilePath,
                    Extension = extension,
                    MaxChars = Math.Max(1, resolved.Snapshot.MaxChars),
                    EnableLegacyConversion = resolved.Snapshot.EnableLegacyConversion,
                    MaxConvertedFileBytes = resolved.Snapshot.MaxConvertedFileBytes
                }, cancellationToken);

                if (!extraction.Success)
                {
                    return await FinishFailedAsync(request, job, extraction.TerminalStatus, extraction.ErrorCode ?? OfficeErrorCodes.ExtractionFailed, extraction.ErrorMessage ?? "Extraccion Office fallo.", stopwatch, usuario);
                }

                var quality = _qualityEvaluator.Evaluate(new OfficeTextQualityRequest
                {
                    Text = extraction.Text,
                    FileExtension = extension
                });
                if (!quality.IsValid)
                {
                    return await FinishFailedAsync(request, job, OfficeJobStatuses.LowQuality, quality.ErrorCode ?? OfficeErrorCodes.TextQualityLow, quality.ErrorMessage ?? "Calidad de texto Office insuficiente.", stopwatch, usuario, extraction);
                }

                var artifact = await _artifactStore.StoreAsync(new OfficeArtifactStoreRequest
                {
                    OfficeJobId = job.Id,
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    ArtifactType = OfficeArtifactTypes.PlainText,
                    Content = extraction.Text,
                    FileName = "plain_text.txt",
                    Context = request.Context,
                    RetentionPolicy = resolved.Snapshot.ArtifactPolicy,
                    MimeType = "text/plain",
                    DefaultDbAlias = request.DefaultDbAlias,
                    Usuario = usuario
                }, cancellationToken);

                if (!artifact.Success || artifact.Artifact?.ArtifactId == null)
                {
                    return await FinishFailedAsync(request, job, OfficeJobStatuses.Failed, artifact.ErrorCode ?? "OFFICE_ARTIFACT_STORE_FAILED", artifact.ErrorMessage ?? "No fue posible persistir el texto Office.", stopwatch, usuario, extraction);
                }

                var chunkResult = await _chunkService.ChunkAsync(
                    job.Id,
                    artifact.Artifact.ArtifactId.Value,
                    extraction.Text,
                    request.DefaultDbAlias,
                    usuario,
                    cancellationToken);

                if (!chunkResult.Success)
                {
                    return await FinishFailedAsync(request, job, OfficeJobStatuses.Failed, chunkResult.ErrorCode ?? "OFFICE_CHUNK_FAILED", chunkResult.ErrorMessage ?? "No fue posible segmentar el texto Office.", stopwatch, usuario, extraction);
                }

                job.Status = OfficeJobStatuses.Ready;
                job.TextLength = extraction.Text.Length;
                job.PageCount = extraction.PageCount ?? extraction.SheetCount;
                job.FinishedAt = DateTime.UtcNow;
                await _jobRepository.CompleteAsync(job, request.DefaultDbAlias, usuario);

                stopwatch.Stop();
                _logger.LogInformation(
                    "office_extraction_completed requestId={RequestId} usuarioId={UsuarioId} operationId={OperationId} stableSourceId={StableSourceId} extension={Extension} provider={Provider} officeJobId={OfficeJobId} artifactId={ArtifactId} chunkCount={ChunkCount} textLength={TextLength} durationMs={DurationMs} metaStatus={MetaStatus}",
                    request.RequestId,
                    request.UsuarioId,
                    request.OperationId,
                    request.StableSourceId,
                    extension,
                    extraction.Provider,
                    job.Id,
                    artifact.Artifact.ArtifactId.Value,
                    chunkResult.ChunkCount,
                    extraction.Text.Length,
                    stopwatch.ElapsedMilliseconds,
                    OfficeJobStatuses.Ready);

                return new OfficeExtractionResult
                {
                    Success = true,
                    OfficeJobId = job.Id,
                    PlainTextArtifactId = artifact.Artifact.ArtifactId.Value,
                    ChunkCount = chunkResult.ChunkCount,
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    Status = OfficeJobStatuses.Ready,
                    Provider = extraction.Provider,
                    FileExtension = extension,
                    ExtractedText = extraction.Text,
                    TextLength = extraction.Text.Length,
                    SheetCount = extraction.SheetCount,
                    PageCount = extraction.PageCount,
                    TextWasTruncated = extraction.TextWasTruncated,
                    TextChunkingRecommended = chunkResult.ChunkCount > 1,
                    UsedLegacyConversion = extraction.UsedLegacyConversion,
                    ConvertedFilePath = extraction.ConvertedFilePath,
                    DurationMs = stopwatch.ElapsedMilliseconds
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "office_extraction_failed requestId={RequestId} usuarioId={UsuarioId} operationId={OperationId} stableSourceId={StableSourceId} extension={Extension} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    request?.RequestId,
                    request?.UsuarioId,
                    request?.OperationId,
                    request?.StableSourceId,
                    extension,
                    stopwatch.ElapsedMilliseconds,
                    OfficeErrorCodes.ExtractionFailed,
                    OfficeJobStatuses.Failed);

                if (job != null)
                {
                    return await FinishFailedAsync(request, job, OfficeJobStatuses.Failed, OfficeErrorCodes.ExtractionFailed, "No fue posible extraer texto Office.", stopwatch, usuario);
                }

                return Fail(request, null, OfficeJobStatuses.Failed, OfficeErrorCodes.ExtractionFailed, "No fue posible extraer texto Office.", stopwatch);
            }
        }

        private async Task<OfficeJob> CreateAndStartJobAsync(
            OfficeExtractionRequest request,
            string extension,
            ResolveOfficeConfigurationResponseDto resolved,
            string usuario)
        {
            var job = new OfficeJob
            {
                OperationId = request.OperationId.Trim(),
                StableSourceId = request.StableSourceId.Trim(),
                InputFilePath = request.InputFilePath.Trim(),
                InputFileHash = request.InputFileHash,
                InputFileSizeBytes = request.InputFileSizeBytes,
                ProfileConfigId = resolved.ProfileConfigId,
                Provider = resolved.Provider,
                Status = "queued",
                AttemptCount = 0,
                SelectedConfigJson = JsonSerializer.Serialize(resolved.Snapshot, JsonOptions),
                CreatedAt = DateTime.UtcNow
            };

            job.Id = await _jobRepository.CreateQueuedJobAsync(job, request.DefaultDbAlias, usuario);
            var started = await _jobRepository.TryStartAsync(job, request.DefaultDbAlias, usuario);
            if (!started)
            {
                throw new InvalidOperationException($"No fue posible iniciar job Office para extension {extension}.");
            }

            job.Status = OfficeJobStatuses.Processing;
            job.StartedAt = DateTime.UtcNow;
            job.AttemptCount += 1;
            return job;
        }

        private async Task<OfficeExtractionResult> FinishFailedAsync(
            OfficeExtractionRequest request,
            OfficeJob job,
            string status,
            string errorCode,
            string errorMessage,
            Stopwatch stopwatch,
            string usuario,
            OfficeTextExtractionResult? extraction = null)
        {
            job.Status = status;
            job.ErrorCode = errorCode;
            job.ErrorMessage = errorMessage;
            job.TextLength = extraction?.Text?.Length;
            job.PageCount = extraction?.PageCount ?? extraction?.SheetCount;
            job.FinishedAt = DateTime.UtcNow;
            await _jobRepository.FailAsync(job, request.DefaultDbAlias, usuario);

            return Fail(request, job.Id, status, errorCode, errorMessage, stopwatch, extraction);
        }

        private static (string Code, string Message, string Status)? ValidateRequest(OfficeExtractionRequest request)
        {
            if (request == null)
            {
                return (OfficeErrorCodes.ExtractionFailed, "La solicitud de extraccion Office es obligatoria.", OfficeJobStatuses.Failed);
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return (OfficeErrorCodes.ExtractionFailed, "operationId es obligatorio.", OfficeJobStatuses.Failed);
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return (OfficeErrorCodes.ExtractionFailed, "stableSourceId es obligatorio.", OfficeJobStatuses.Failed);
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return (OfficeErrorCodes.ExtractionFailed, "defaultDbAlias es obligatorio.", OfficeJobStatuses.Failed);
            }

            if (string.IsNullOrWhiteSpace(request.InputFilePath))
            {
                return (OfficeErrorCodes.InvalidSafePath, "Ruta interna Office requerida.", OfficeJobStatuses.Failed);
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(request.InputFilePath);
            }
            catch (Exception)
            {
                return (OfficeErrorCodes.InvalidSafePath, "Ruta interna Office invalida.", OfficeJobStatuses.Failed);
            }

            if (!string.Equals(fullPath, request.InputFilePath, StringComparison.OrdinalIgnoreCase)
                && request.InputFilePath.Contains("..", StringComparison.Ordinal))
            {
                return (OfficeErrorCodes.InvalidSafePath, "Ruta interna Office no segura.", OfficeJobStatuses.Failed);
            }

            if (!File.Exists(fullPath))
            {
                return (OfficeErrorCodes.FileNotFound, "Archivo Office no existe.", OfficeJobStatuses.Failed);
            }

            if (string.IsNullOrWhiteSpace(request.FileExtension))
            {
                return (OfficeErrorCodes.UnsupportedExtension, "fileExtension es obligatorio.", OfficeJobStatuses.Unsupported);
            }

            return null;
        }

        private static OfficeExtractionResult Fail(
            OfficeExtractionRequest? request,
            long? officeJobId,
            string status,
            string errorCode,
            string errorMessage,
            Stopwatch stopwatch,
            OfficeTextExtractionResult? extraction = null)
        {
            stopwatch.Stop();
            return new OfficeExtractionResult
            {
                Success = false,
                OfficeJobId = officeJobId,
                OperationId = request?.OperationId ?? string.Empty,
                StableSourceId = request?.StableSourceId ?? string.Empty,
                Status = status,
                Provider = extraction?.Provider ?? string.Empty,
                FileExtension = NormalizeExtension(request?.FileExtension ?? string.Empty),
                ExtractedText = extraction?.Text,
                TextLength = extraction?.Text?.Length,
                SheetCount = extraction?.SheetCount,
                PageCount = extraction?.PageCount,
                TextWasTruncated = extraction?.TextWasTruncated ?? false,
                UsedLegacyConversion = extraction?.UsedLegacyConversion ?? false,
                ConvertedFilePath = extraction?.ConvertedFilePath,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                UserMessage = errorMessage,
                DurationMs = stopwatch.ElapsedMilliseconds
            };
        }

        private static string NormalizeExtension(string extension)
        {
            var value = extension.Trim().ToLowerInvariant();
            return value.StartsWith(".", StringComparison.Ordinal) ? value[1..] : value;
        }
    }
}
