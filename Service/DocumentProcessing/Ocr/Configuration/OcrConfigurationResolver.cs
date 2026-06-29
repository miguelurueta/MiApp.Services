using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Ocr;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Ocr.Configuration
{
    public interface IOcrConfigurationResolver
    {
        Task<ResolveOcrConfigurationResponseDto> ResolveAsync(
            ResolveOcrConfigurationRequestDto request,
            CancellationToken cancellationToken = default);

        Task<CreateOcrJobResponseDto> CreatePreparedJobAsync(
            CreateOcrJobRequestDto request,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public sealed class OcrConfigurationResolver : IOcrConfigurationResolver
    {
        private const string FallbackProfileKey = "appsettings-fallback";
        private readonly IOcrConfigurationRepository _configurationRepository;
        private readonly IOcrJobRepository _jobRepository;
        private readonly RespuestaHistoricalOcrOptions _fallbackOptions;
        private readonly ILogger<OcrConfigurationResolver> _logger;

        public OcrConfigurationResolver(
            IOcrConfigurationRepository configurationRepository,
            IOcrJobRepository jobRepository,
            IOptions<RespuestaHistoricalOcrOptions> fallbackOptions,
            ILogger<OcrConfigurationResolver> logger)
        {
            _configurationRepository = configurationRepository;
            _jobRepository = jobRepository;
            _fallbackOptions = fallbackOptions.Value;
            _logger = logger;
        }

        public async Task<ResolveOcrConfigurationResponseDto> ResolveAsync(
            ResolveOcrConfigurationRequestDto request,
            CancellationToken cancellationToken = default)
        {
            var validationError = ValidateResolveRequest(request);
            if (validationError != null)
            {
                return Fail(validationError.Value.Code, validationError.Value.Message);
            }

            try
            {
                var effective = await ResolveEffectiveConfigurationAsync(request);
                var snapshot = BuildSnapshot(effective);

                _logger.LogInformation(
                    "OCR configuration resolved operationId={OperationId} stableSourceId={StableSourceId} profileKey={ProfileKey} provider={Provider} usedFallback={UsedFallback}",
                    request.OperationId,
                    request.StableSourceId,
                    snapshot.ProfileKey,
                    snapshot.Provider,
                    snapshot.UsedFallback);

                if (snapshot.UsedFallback)
                {
                    _logger.LogWarning(
                        "OCR configuration fallback used operationId={OperationId} stableSourceId={StableSourceId} reason={FallbackReason}",
                        request.OperationId,
                        request.StableSourceId,
                        snapshot.FallbackReason);
                }

                return new ResolveOcrConfigurationResponseDto
                {
                    Success = true,
                    Provider = effective.Provider,
                    ProfileKey = effective.ProfileKey,
                    EngineConfigId = effective.EngineConfigId,
                    ProfileConfigId = effective.ProfileConfigId,
                    UsedFallback = effective.UsedFallback,
                    FallbackReason = effective.FallbackReason,
                    Snapshot = ToDto(snapshot)
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "OCR configuration resolution failed operationId={OperationId} stableSourceId={StableSourceId}",
                    request.OperationId,
                    request.StableSourceId);

                return Fail("OCR_CONFIG_RESOLUTION_FAILED", "No fue posible resolver la configuracion OCR.");
            }
        }

        public async Task<CreateOcrJobResponseDto> CreatePreparedJobAsync(
            CreateOcrJobRequestDto request,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var resolveRequest = new ResolveOcrConfigurationRequestDto
            {
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                FileExtension = request.FileExtension,
                SourceKind = request.SourceKind,
                RequestedProfileKey = request.RequestedProfileKey,
                FileSizeBytes = request.InputFileSizeBytes,
                DefaultDbAlias = request.DefaultDbAlias,
                Metadata = request.Metadata
            };

            var resolved = await ResolveAsync(resolveRequest, cancellationToken);
            if (!resolved.Success)
            {
                return new CreateOcrJobResponseDto
                {
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    ErrorCode = resolved.ErrorCode,
                    UserMessage = resolved.UserMessage,
                    UsedFallback = resolved.UsedFallback
                };
            }

            var snapshotJson = JsonSerializer.Serialize(resolved.Snapshot);
            var job = new OcrJob
            {
                OperationId = request.OperationId.Trim(),
                StableSourceId = request.StableSourceId.Trim(),
                InputFilePath = request.InputFilePath?.Trim() ?? string.Empty,
                InputFileHash = request.InputFileHash,
                InputFileSizeBytes = request.InputFileSizeBytes,
                ProfileConfigId = resolved.ProfileConfigId,
                Provider = resolved.Provider,
                Status = "prepared",
                PageCount = request.PageCount,
                AttemptCount = 0,
                SelectedConfigJson = snapshotJson,
                CreatedAt = DateTime.UtcNow
            };

            var jobId = await _jobRepository.CreatePreparedJobAsync(
                job,
                request.DefaultDbAlias,
                string.IsNullOrWhiteSpace(usuario) ? "system" : usuario.Trim());

            _logger.LogInformation(
                "OCR prepared job created operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} provider={Provider} profileKey={ProfileKey}",
                request.OperationId,
                request.StableSourceId,
                jobId,
                resolved.Provider,
                resolved.ProfileKey);

            return new CreateOcrJobResponseDto
            {
                OcrJobId = jobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                Status = "prepared",
                Provider = resolved.Provider,
                ProfileKey = resolved.ProfileKey,
                UsedFallback = resolved.UsedFallback
            };
        }

        private async Task<OcrEffectiveConfiguration> ResolveEffectiveConfigurationAsync(
            ResolveOcrConfigurationRequestDto request)
        {
            var profile = await _configurationRepository.GetActiveProfileAsync(
                request.DefaultDbAlias,
                request.SourceKind,
                request.FileExtension,
                request.RequestedProfileKey);

            if (profile == null)
            {
                return BuildFallback(
                    request,
                    string.IsNullOrWhiteSpace(request.RequestedProfileKey)
                        ? "No hay perfil OCR activo compatible en ra_ocr_profile_config."
                        : "El perfil OCR solicitado no existe activo o no es compatible.");
            }

            var engine = await _configurationRepository.GetActiveEngineAsync(
                request.DefaultDbAlias,
                profile.EngineConfigId);

            if (engine == null)
            {
                return BuildFallback(request, "El motor OCR asociado al perfil no existe activo en ra_ocr_engine_config.");
            }

            return new OcrEffectiveConfiguration
            {
                Provider = engine.Provider,
                ProfileKey = profile.ProfileKey,
                EngineConfigId = engine.Id,
                ProfileConfigId = profile.Id,
                SourceKind = profile.SourceKind,
                FileExtensions = profile.FileExtensions,
                Languages = engine.Languages,
                TimeoutSeconds = engine.TimeoutSeconds,
                MaxParallelJobs = engine.MaxParallelJobs,
                ForceOcr = profile.ForceOcr,
                RedoOcr = profile.RedoOcr,
                SkipText = profile.SkipText,
                Deskew = profile.Deskew,
                OptimizeLevel = profile.OptimizeLevel,
                MinTextLength = profile.MinTextLength,
                MinMeanConfidence = profile.MinMeanConfidence,
                MaxFileBytes = profile.MaxFileBytes,
                MaxPages = profile.MaxPages,
                OutputPdfMode = profile.OutputPdfMode,
                PdfaVersion = profile.PdfaVersion,
                ValidatePdfa = profile.ValidatePdfa,
                PdfaFailureAction = profile.PdfaFailureAction,
                TesseractExecutablePath = _fallbackOptions.TesseractExecutablePath,
                OcrMyPdfExecutablePath = _fallbackOptions.OcrMyPdfExecutablePath,
                GhostscriptExecutablePath = _fallbackOptions.GhostscriptExecutablePath
            };
        }

        private OcrEffectiveConfiguration BuildFallback(
            ResolveOcrConfigurationRequestDto request,
            string reason)
        {
            return new OcrEffectiveConfiguration
            {
                Provider = string.IsNullOrWhiteSpace(_fallbackOptions.Provider) ? "TesseractLocal" : _fallbackOptions.Provider.Trim(),
                ProfileKey = FallbackProfileKey,
                SourceKind = string.IsNullOrWhiteSpace(request.SourceKind) ? "generic" : request.SourceKind.Trim(),
                FileExtensions = string.IsNullOrWhiteSpace(request.FileExtension) ? "*" : NormalizeExtension(request.FileExtension),
                Languages = _fallbackOptions.Languages,
                TimeoutSeconds = _fallbackOptions.TimeoutSeconds,
                MaxParallelJobs = Math.Max(1, _fallbackOptions.OcrMyPdfJobs),
                ForceOcr = _fallbackOptions.OcrMyPdfForceOcr,
                RedoOcr = _fallbackOptions.OcrMyPdfRedoOcr,
                SkipText = _fallbackOptions.OcrMyPdfSkipText,
                Deskew = _fallbackOptions.OcrMyPdfDeskew,
                OptimizeLevel = _fallbackOptions.OcrMyPdfOptimize,
                MinTextLength = _fallbackOptions.MinTextLength,
                MinMeanConfidence = _fallbackOptions.MinMeanConfidence,
                OutputPdfMode = "pdf",
                PdfaFailureAction = "fallback_pdf",
                TesseractExecutablePath = _fallbackOptions.TesseractExecutablePath,
                OcrMyPdfExecutablePath = _fallbackOptions.OcrMyPdfExecutablePath,
                GhostscriptExecutablePath = _fallbackOptions.GhostscriptExecutablePath,
                UsedFallback = true,
                FallbackReason = reason
            };
        }

        private static OcrConfigurationSnapshot BuildSnapshot(OcrEffectiveConfiguration effective)
        {
            return new OcrConfigurationSnapshot
            {
                Provider = effective.Provider,
                ProfileKey = effective.ProfileKey,
                EngineConfigId = effective.EngineConfigId,
                ProfileConfigId = effective.ProfileConfigId,
                SourceKind = effective.SourceKind,
                FileExtensions = effective.FileExtensions,
                Languages = effective.Languages,
                TimeoutSeconds = effective.TimeoutSeconds,
                MaxParallelJobs = effective.MaxParallelJobs,
                ForceOcr = effective.ForceOcr,
                RedoOcr = effective.RedoOcr,
                SkipText = effective.SkipText,
                Deskew = effective.Deskew,
                OptimizeLevel = effective.OptimizeLevel,
                MinTextLength = effective.MinTextLength,
                MinMeanConfidence = effective.MinMeanConfidence,
                MaxFileBytes = effective.MaxFileBytes,
                MaxPages = effective.MaxPages,
                OutputPdfMode = effective.OutputPdfMode,
                PdfaVersion = effective.PdfaVersion,
                ValidatePdfa = effective.ValidatePdfa,
                PdfaFailureAction = effective.PdfaFailureAction,
                UsedFallback = effective.UsedFallback,
                FallbackReason = effective.FallbackReason,
                ResolvedAt = DateTime.UtcNow
            };
        }

        private static OcrConfigurationSnapshotDto ToDto(OcrConfigurationSnapshot snapshot)
        {
            return new OcrConfigurationSnapshotDto
            {
                Provider = snapshot.Provider,
                ProfileKey = snapshot.ProfileKey,
                SourceKind = snapshot.SourceKind,
                Languages = snapshot.Languages,
                TimeoutSeconds = snapshot.TimeoutSeconds,
                ForceOcr = snapshot.ForceOcr,
                RedoOcr = snapshot.RedoOcr,
                SkipText = snapshot.SkipText,
                Deskew = snapshot.Deskew,
                OptimizeLevel = snapshot.OptimizeLevel,
                MinTextLength = snapshot.MinTextLength,
                MinMeanConfidence = snapshot.MinMeanConfidence,
                OutputPdfMode = snapshot.OutputPdfMode,
                PdfaVersion = snapshot.PdfaVersion,
                ValidatePdfa = snapshot.ValidatePdfa,
                PdfaFailureAction = snapshot.PdfaFailureAction,
                UsedFallback = snapshot.UsedFallback,
                ResolvedAt = snapshot.ResolvedAt
            };
        }

        private static (string Code, string Message)? ValidateResolveRequest(
            ResolveOcrConfigurationRequestDto request)
        {
            if (request == null)
            {
                return ("OCR_CONFIG_REQUEST_REQUIRED", "La solicitud de configuracion OCR es obligatoria.");
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return ("OCR_CONFIG_OPERATION_REQUIRED", "operationId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return ("OCR_CONFIG_SOURCE_REQUIRED", "stableSourceId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.FileExtension))
            {
                return ("OCR_CONFIG_EXTENSION_REQUIRED", "fileExtension es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("OCR_CONFIG_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static ResolveOcrConfigurationResponseDto Fail(string code, string message)
        {
            return new ResolveOcrConfigurationResponseDto
            {
                Success = false,
                ErrorCode = code,
                UserMessage = message
            };
        }

        private static string NormalizeExtension(string fileExtension)
        {
            var normalized = fileExtension.Trim().ToLowerInvariant();
            return normalized.StartsWith(".", StringComparison.Ordinal)
                ? normalized[1..]
                : normalized;
        }
    }
}
