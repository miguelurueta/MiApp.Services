using System.Text.Json;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Office.Conversion
{
    public interface IOfficeDocumentConversionService
    {
        Task<OfficeConversionResult> ConvertAsync(
            OfficeConversionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeConversionRequest
    {
        public long OfficeJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string InputExtension { get; set; } = string.Empty;
        public string OutputDocumentMode { get; set; } = "none";
        public string? PdfaVersion { get; set; }
        public string ArtifactsRoot { get; set; } = string.Empty;
        public string Provider { get; set; } = "LibreOfficeHeadless";
        public string ConverterExecutablePath { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 60;
    }

    public sealed class OfficeConversionResult
    {
        public bool Success { get; set; }
        public string Status { get; set; } = OfficeJobStatuses.ConversionFailed;
        public string OutputDocumentMode { get; set; } = "none";
        public string? OutputFilePath { get; set; }
        public string? OutputMimeType { get; set; }
        public bool PdfaRequested { get; set; }
        public bool PdfaValidated { get; set; }
        public string? PdfaVersion { get; set; }
        public string? PdfaValidationReportPath { get; set; }
        public string? StdoutLogPath { get; set; }
        public string? StderrLogPath { get; set; }
        public string? ManifestPath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeDocumentConversionService : IOfficeDocumentConversionService
    {
        private readonly IOfficeDocumentConverter _converter;
        private readonly IOfficePdfaValidator _pdfaValidator;
        private readonly ILogger<OfficeDocumentConversionService> _logger;

        public OfficeDocumentConversionService(
            IOfficeDocumentConverter converter,
            IOfficePdfaValidator pdfaValidator,
            ILogger<OfficeDocumentConversionService> logger)
        {
            _converter = converter;
            _pdfaValidator = pdfaValidator;
            _logger = logger;
        }

        public async Task<OfficeConversionResult> ConvertAsync(
            OfficeConversionRequest request,
            CancellationToken cancellationToken = default)
        {
            var mode = NormalizeMode(request.OutputDocumentMode);
            if (mode == "none")
            {
                return Fail(request, mode, OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionDisabled, "La conversion Office esta deshabilitada por perfil.");
            }

            if (!File.Exists(request.InputFilePath))
            {
                return Fail(request, mode, OfficeJobStatuses.Failed, OfficeErrorCodes.FileNotFound, "El archivo Office de entrada no existe.");
            }

            var workDir = ResolveWorkDirectory(request);
            Directory.CreateDirectory(workDir);
            var stdoutPath = Path.Combine(workDir, "stdout.log");
            var stderrPath = Path.Combine(workDir, "stderr.log");

            _logger.LogInformation(
                "office_conversion_started operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} outputDocumentMode={OutputDocumentMode} provider={Provider}",
                request.OperationId,
                request.StableSourceId,
                request.OfficeJobId,
                mode,
                request.Provider);

            var result = mode switch
            {
                "pdf" or "pdfa" or "docx" => await ConvertWithDelegatedServiceAsync(request, mode, workDir, stdoutPath, stderrPath, cancellationToken),
                _ => Fail(request, mode, OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionFailed, "Modo de conversion Office no soportado.")
            };

            result.StdoutLogPath = File.Exists(stdoutPath) ? stdoutPath : null;
            result.StderrLogPath = File.Exists(stderrPath) ? stderrPath : null;
            if (result.Success && mode == "pdfa")
            {
                result = await ValidatePdfaAsync(request, result, workDir, cancellationToken);
            }

            await WriteManifestAsync(request, result, cancellationToken);

            if (result.Success)
            {
                _logger.LogInformation(
                    "office_conversion_completed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} outputDocumentMode={OutputDocumentMode}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    mode);
            }
            else
            {
                _logger.LogWarning(
                    "office_conversion_failed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} outputDocumentMode={OutputDocumentMode} errorCode={ErrorCode}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    mode,
                    result.ErrorCode);
            }

            return result;
        }

        private async Task<OfficeConversionResult> ConvertWithDelegatedServiceAsync(
            OfficeConversionRequest request,
            string mode,
            string workDir,
            string stdoutPath,
            string stderrPath,
            CancellationToken cancellationToken)
        {
            var converterResult = await _converter.ConvertAsync(new OfficeDocumentConverterRequest
            {
                InputFilePath = request.InputFilePath,
                OutputDirectory = workDir,
                OutputDocumentMode = mode == "pdfa" ? "pdf" : mode,
                ConverterExecutablePath = request.ConverterExecutablePath,
                StdoutLogPath = stdoutPath,
                StderrLogPath = stderrPath,
                TimeoutSeconds = request.TimeoutSeconds
            }, cancellationToken);

            if (!converterResult.Success)
            {
                var status = string.Equals(converterResult.ErrorCode, OfficeErrorCodes.ConverterUnavailable, StringComparison.OrdinalIgnoreCase)
                    ? OfficeJobStatuses.ConverterUnavailable
                    : OfficeJobStatuses.ConversionFailed;
                return Fail(
                    request,
                    mode,
                    status,
                    converterResult.ErrorCode ?? OfficeErrorCodes.ConversionFailed,
                    converterResult.ErrorMessage ?? "No fue posible convertir el documento Office.");
            }

            return new OfficeConversionResult
            {
                Success = true,
                Status = OfficeJobStatuses.ConversionCompleted,
                OutputDocumentMode = mode,
                OutputFilePath = converterResult.OutputFilePath,
                OutputMimeType = converterResult.OutputMimeType,
                PdfaRequested = mode == "pdfa",
                PdfaVersion = request.PdfaVersion
            };
        }

        private async Task<OfficeConversionResult> ValidatePdfaAsync(
            OfficeConversionRequest request,
            OfficeConversionResult result,
            string workDir,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(result.OutputFilePath) || !File.Exists(result.OutputFilePath))
            {
                return Fail(request, "pdfa", OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionFailed, "No existe PDF generado para validar PDF/A.");
            }

            var reportPath = Path.Combine(workDir, "pdfa-validation-report.txt");
            var validation = await _pdfaValidator.ValidateAsync(new OfficePdfaValidationRequest
            {
                InputPdfPath = result.OutputFilePath,
                PdfaVersion = string.IsNullOrWhiteSpace(request.PdfaVersion) ? "PDF/A" : request.PdfaVersion.Trim(),
                ReportPath = reportPath
            }, cancellationToken);

            result.PdfaRequested = true;
            result.PdfaVersion = string.IsNullOrWhiteSpace(request.PdfaVersion) ? "PDF/A" : request.PdfaVersion.Trim();
            result.PdfaValidationReportPath = validation.ReportPath;

            if (!validation.IsAvailable)
            {
                result.Success = false;
                result.Status = OfficeJobStatuses.PdfaUnavailable;
                result.PdfaValidated = false;
                result.ErrorCode = OfficeErrorCodes.PdfaUnavailable;
                result.ErrorMessage = validation.ErrorMessage ?? "Validador PDF/A no disponible.";
                return result;
            }

            if (!validation.IsValid)
            {
                result.Success = false;
                result.Status = OfficeJobStatuses.ConversionFailed;
                result.PdfaValidated = false;
                result.ErrorCode = validation.ErrorCode ?? OfficeErrorCodes.PdfaValidationFailed;
                result.ErrorMessage = validation.ErrorMessage ?? "La validacion PDF/A fallo.";
                return result;
            }

            result.Success = true;
            result.Status = OfficeJobStatuses.ConversionCompleted;
            result.PdfaValidated = true;
            result.ErrorCode = null;
            result.ErrorMessage = null;
            return result;
        }

        private async Task WriteManifestAsync(
            OfficeConversionRequest request,
            OfficeConversionResult result,
            CancellationToken cancellationToken)
        {
            var workDir = ResolveWorkDirectory(request);
            Directory.CreateDirectory(workDir);
            var manifestPath = Path.Combine(workDir, "manifest.json");
            var manifest = new
            {
                request.OfficeJobId,
                request.OperationId,
                request.StableSourceId,
                inputExtension = request.InputExtension,
                result.OutputDocumentMode,
                result.Status,
                result.Success,
                result.OutputMimeType,
                result.PdfaRequested,
                result.PdfaValidated,
                result.PdfaVersion,
                result.PdfaValidationReportPath,
                result.ErrorCode,
                createdAtUtc = DateTime.UtcNow
            };
            await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest), cancellationToken);
            result.ManifestPath = manifestPath;
        }

        private static string ResolveWorkDirectory(OfficeConversionRequest request)
        {
            var root = string.IsNullOrWhiteSpace(request.ArtifactsRoot)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "DocumentProcessing", "OfficeConversion")
                : request.ArtifactsRoot.Trim();
            return Path.Combine(
                Path.GetFullPath(root),
                "conversion",
                request.OfficeJobId.ToString("D10", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static OfficeConversionResult Fail(
            OfficeConversionRequest request,
            string mode,
            string status,
            string errorCode,
            string errorMessage)
        {
            return new OfficeConversionResult
            {
                Success = false,
                Status = status,
                OutputDocumentMode = mode,
                PdfaRequested = string.Equals(mode, "pdfa", StringComparison.OrdinalIgnoreCase),
                PdfaVersion = request.PdfaVersion,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage
            };
        }

        private static string NormalizeMode(string? mode)
        {
            return string.IsNullOrWhiteSpace(mode)
                ? "none"
                : mode.Trim().ToLowerInvariant();
        }
    }
}
