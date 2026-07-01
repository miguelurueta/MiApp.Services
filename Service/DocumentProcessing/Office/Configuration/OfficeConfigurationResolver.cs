using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Office;
using MiApp.Models.Models.DocumentProcessing.Office;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Office.Configuration
{
    public interface IOfficeConfigurationResolver
    {
        Task<ResolveOfficeConfigurationResponseDto> ResolveAsync(
            ResolveOfficeConfigurationRequestDto request,
            CancellationToken cancellationToken = default);

        Task<CreateOfficeJobResponseDto> CreatePreparedJobAsync(
            CreateOfficeJobRequestDto request,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeConfigurationResolver : IOfficeConfigurationResolver
    {
        private const string FallbackProfileKey = "appsettings-fallback";
        private const int DefaultMaxChars = 120_000;
        private readonly IOfficeConfigurationRepository _configurationRepository;
        private readonly IOfficeJobRepository _jobRepository;
        private readonly RespuestaHistoricalOfficeExtractionOptions _fallbackOptions;
        private readonly ILogger<OfficeConfigurationResolver> _logger;

        public OfficeConfigurationResolver(
            IOfficeConfigurationRepository configurationRepository,
            IOfficeJobRepository jobRepository,
            IOptions<RespuestaHistoricalOfficeExtractionOptions> fallbackOptions,
            ILogger<OfficeConfigurationResolver> logger)
        {
            _configurationRepository = configurationRepository;
            _jobRepository = jobRepository;
            _fallbackOptions = fallbackOptions.Value;
            _logger = logger;
        }

        public async Task<ResolveOfficeConfigurationResponseDto> ResolveAsync(
            ResolveOfficeConfigurationRequestDto request,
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
                    "Office configuration resolved operationId={OperationId} stableSourceId={StableSourceId} profileKey={ProfileKey} provider={Provider} usedFallback={UsedFallback}",
                    request.OperationId,
                    request.StableSourceId,
                    snapshot.ProfileKey,
                    snapshot.Provider,
                    snapshot.UsedFallback);

                if (snapshot.UsedFallback)
                {
                    _logger.LogWarning(
                        "Office configuration fallback used operationId={OperationId} stableSourceId={StableSourceId} reason={FallbackReason}",
                        request.OperationId,
                        request.StableSourceId,
                        snapshot.FallbackReason);
                }

                return new ResolveOfficeConfigurationResponseDto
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
                    "Office configuration resolution failed operationId={OperationId} stableSourceId={StableSourceId}",
                    request.OperationId,
                    request.StableSourceId);

                return Fail("OFFICE_CONFIG_RESOLUTION_FAILED", "No fue posible resolver la configuracion Office.");
            }
        }

        public async Task<CreateOfficeJobResponseDto> CreatePreparedJobAsync(
            CreateOfficeJobRequestDto request,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var resolveRequest = new ResolveOfficeConfigurationRequestDto
            {
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                FileExtension = request.FileExtension,
                RequestedProfileKey = request.RequestedProfileKey,
                FileSizeBytes = request.InputFileSizeBytes,
                PageCount = request.PageCount,
                DefaultDbAlias = request.DefaultDbAlias,
                Metadata = request.Metadata
            };

            var resolved = await ResolveAsync(resolveRequest, cancellationToken);
            if (!resolved.Success)
            {
                return new CreateOfficeJobResponseDto
                {
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    ErrorCode = resolved.ErrorCode,
                    UserMessage = resolved.UserMessage,
                    UsedFallback = resolved.UsedFallback
                };
            }

            var job = new OfficeJob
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
                SelectedConfigJson = JsonSerializer.Serialize(resolved.Snapshot),
                CreatedAt = DateTime.UtcNow
            };

            var jobId = await _jobRepository.CreatePreparedJobAsync(
                job,
                request.DefaultDbAlias,
                string.IsNullOrWhiteSpace(usuario) ? "system" : usuario.Trim());

            _logger.LogInformation(
                "Office prepared job created operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} provider={Provider} profileKey={ProfileKey}",
                request.OperationId,
                request.StableSourceId,
                jobId,
                resolved.Provider,
                resolved.ProfileKey);

            return new CreateOfficeJobResponseDto
            {
                OfficeJobId = jobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                Status = "prepared",
                Provider = resolved.Provider,
                ProfileKey = resolved.ProfileKey,
                UsedFallback = resolved.UsedFallback
            };
        }

        private async Task<OfficeEffectiveConfiguration> ResolveEffectiveConfigurationAsync(
            ResolveOfficeConfigurationRequestDto request)
        {
            var profile = await _configurationRepository.GetActiveProfileAsync(
                request.DefaultDbAlias,
                request.FileExtension,
                request.RequestedProfileKey);

            if (profile == null)
            {
                return BuildFallback(
                    request,
                    string.IsNullOrWhiteSpace(request.RequestedProfileKey)
                        ? "No hay perfil Office activo compatible en ra_office_profile_config."
                        : "El perfil Office solicitado no existe activo o no es compatible.");
            }

            var engine = await _configurationRepository.GetActiveEngineAsync(
                request.DefaultDbAlias,
                profile.EngineConfigId);

            if (engine == null)
            {
                return BuildFallback(request, "El motor Office asociado al perfil no existe activo en ra_office_engine_config.");
            }

            var executableConfig = ParseExecutableConfig(engine.ExecutableConfigJson);
            return new OfficeEffectiveConfiguration
            {
                Provider = engine.Provider,
                ProfileKey = profile.ProfileKey,
                EngineConfigId = engine.Id,
                ProfileConfigId = profile.Id,
                FileExtensions = profile.FileExtensions,
                SupportedExtensions = engine.SupportedExtensions,
                TimeoutSeconds = engine.TimeoutSeconds,
                MaxParallelJobs = engine.MaxParallelJobs,
                EnableTextExtraction = profile.EnableTextExtraction,
                EnableLegacyConversion = profile.EnableLegacyConversion,
                MaxChars = profile.MaxChars,
                MaxConvertedFileBytes = profile.MaxConvertedFileBytes,
                OutputDocumentMode = profile.OutputDocumentMode,
                ConversionFailureAction = profile.ConversionFailureAction,
                ArtifactPolicy = profile.ArtifactPolicy,
                LibreOfficeExecutablePath = executableConfig.LibreOfficeExecutablePath ?? _fallbackOptions.LibreOfficeExecutablePath,
                ArtifactsRoot = executableConfig.ArtifactsRoot ?? _fallbackOptions.ArtifactsRoot
            };
        }

        private OfficeEffectiveConfiguration BuildFallback(
            ResolveOfficeConfigurationRequestDto request,
            string reason)
        {
            var extension = NormalizeExtension(request.FileExtension);
            return new OfficeEffectiveConfiguration
            {
                Provider = ResolveFallbackProvider(extension),
                ProfileKey = FallbackProfileKey,
                FileExtensions = string.IsNullOrWhiteSpace(extension) ? "*" : extension,
                SupportedExtensions = "docx,xlsx,doc",
                TimeoutSeconds = _fallbackOptions.ConversionTimeoutSeconds,
                MaxParallelJobs = 1,
                EnableTextExtraction = IsExtractionEnabled(extension),
                EnableLegacyConversion = _fallbackOptions.EnableLegacyDocConversion,
                MaxChars = DefaultMaxChars,
                MaxConvertedFileBytes = _fallbackOptions.MaxConvertedFileBytes > 0
                    ? Convert.ToUInt64(_fallbackOptions.MaxConvertedFileBytes)
                    : null,
                OutputDocumentMode = "none",
                ConversionFailureAction = "fail_job",
                ArtifactPolicy = _fallbackOptions.CleanupArtifacts ? "default" : "audit_full",
                LibreOfficeExecutablePath = _fallbackOptions.LibreOfficeExecutablePath,
                ArtifactsRoot = _fallbackOptions.ArtifactsRoot,
                UsedFallback = true,
                FallbackReason = reason
            };
        }

        private static OfficeConfigurationSnapshot BuildSnapshot(OfficeEffectiveConfiguration effective)
        {
            return new OfficeConfigurationSnapshot
            {
                Provider = effective.Provider,
                ProfileKey = effective.ProfileKey,
                EngineConfigId = effective.EngineConfigId,
                ProfileConfigId = effective.ProfileConfigId,
                FileExtensions = effective.FileExtensions,
                SupportedExtensions = effective.SupportedExtensions,
                TimeoutSeconds = effective.TimeoutSeconds,
                MaxParallelJobs = effective.MaxParallelJobs,
                EnableTextExtraction = effective.EnableTextExtraction,
                EnableLegacyConversion = effective.EnableLegacyConversion,
                MaxChars = effective.MaxChars,
                MaxConvertedFileBytes = effective.MaxConvertedFileBytes,
                OutputDocumentMode = effective.OutputDocumentMode,
                ConversionFailureAction = effective.ConversionFailureAction,
                ArtifactPolicy = effective.ArtifactPolicy,
                LibreOfficeExecutablePath = effective.LibreOfficeExecutablePath,
                ArtifactsRoot = effective.ArtifactsRoot,
                UsedFallback = effective.UsedFallback,
                FallbackReason = effective.FallbackReason,
                ResolvedAt = DateTime.UtcNow
            };
        }

        private static OfficeConfigurationSnapshotDto ToDto(OfficeConfigurationSnapshot snapshot)
        {
            return new OfficeConfigurationSnapshotDto
            {
                Provider = snapshot.Provider,
                ProfileKey = snapshot.ProfileKey,
                FileExtensions = snapshot.FileExtensions,
                TimeoutSeconds = snapshot.TimeoutSeconds,
                MaxParallelJobs = snapshot.MaxParallelJobs,
                EnableTextExtraction = snapshot.EnableTextExtraction,
                EnableLegacyConversion = snapshot.EnableLegacyConversion,
                MaxChars = snapshot.MaxChars,
                MaxConvertedFileBytes = snapshot.MaxConvertedFileBytes,
                OutputDocumentMode = snapshot.OutputDocumentMode,
                ConversionFailureAction = snapshot.ConversionFailureAction,
                ArtifactPolicy = snapshot.ArtifactPolicy,
                LibreOfficeExecutablePath = snapshot.LibreOfficeExecutablePath,
                ArtifactsRoot = snapshot.ArtifactsRoot,
                UsedFallback = snapshot.UsedFallback,
                ResolvedAt = snapshot.ResolvedAt
            };
        }

        private bool IsExtractionEnabled(string extension)
        {
            return extension switch
            {
                "docx" => _fallbackOptions.EnableDocxExtraction,
                "xlsx" => _fallbackOptions.EnableXlsxExtraction,
                "doc" => _fallbackOptions.EnableLegacyDocConversion,
                _ => true
            };
        }

        private static string ResolveFallbackProvider(string extension)
        {
            return extension switch
            {
                "xlsx" => "ClosedXmlDirect",
                "docx" => "OpenXmlDirect",
                "doc" => "LibreOfficeHeadless",
                _ => "OpenXmlDirect"
            };
        }

        private static (string? LibreOfficeExecutablePath, string? ArtifactsRoot) ParseExecutableConfig(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return (null, null);
            }

            try
            {
                using var document = JsonDocument.Parse(json);
                var root = document.RootElement;
                return (
                    GetString(root, "libreOfficeExecutablePath"),
                    GetString(root, "artifactsRoot"));
            }
            catch (JsonException)
            {
                return (null, null);
            }
        }

        private static string? GetString(JsonElement root, string propertyName)
        {
            return root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        private static (string Code, string Message)? ValidateResolveRequest(
            ResolveOfficeConfigurationRequestDto request)
        {
            if (request == null)
            {
                return ("OFFICE_CONFIG_REQUEST_REQUIRED", "La solicitud de configuracion Office es obligatoria.");
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return ("OFFICE_CONFIG_OPERATION_REQUIRED", "operationId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return ("OFFICE_CONFIG_SOURCE_REQUIRED", "stableSourceId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.FileExtension))
            {
                return ("OFFICE_CONFIG_EXTENSION_REQUIRED", "fileExtension es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("OFFICE_CONFIG_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static ResolveOfficeConfigurationResponseDto Fail(string code, string message)
        {
            return new ResolveOfficeConfigurationResponseDto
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
