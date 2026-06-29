using System.Security.Cryptography;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using Microsoft.Extensions.Logging;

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
        private readonly ILogger<OcrArtifactStore> _logger;

        public OcrArtifactStore(
            IOcrArtifactRepository artifactRepository,
            ILogger<OcrArtifactStore> logger)
        {
            _artifactRepository = artifactRepository;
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
                var fileInfo = new FileInfo(request.SourceFilePath);
                var hash = await ComputeSha256Async(request.SourceFilePath, cancellationToken);
                var createdAt = DateTime.UtcNow;
                var artifact = new OcrArtifact
                {
                    OcrJobId = request.OcrJobId,
                    ArtifactType = request.ArtifactType.Trim(),
                    ArtifactPath = fileInfo.FullName,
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
                    "ocr_artifact_created operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} artifactType={ArtifactType} artifactPath={ArtifactPath} hash={ArtifactHash} size={SizeBytes} retentionPolicy={RetentionPolicy}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OcrJobId,
                    descriptor.ArtifactType,
                    descriptor.InternalPath,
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
            return new OcrArtifactManifest
            {
                OcrJobId = ocrJobId,
                OperationId = operationId,
                StableSourceId = stableSourceId,
                Artifacts = artifacts.Select(artifact => ToDescriptor(artifact, artifact.Id)).ToList(),
                GeneratedAt = DateTime.UtcNow
            };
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

            if (string.IsNullOrWhiteSpace(request.SourceFilePath) || !File.Exists(request.SourceFilePath))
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
