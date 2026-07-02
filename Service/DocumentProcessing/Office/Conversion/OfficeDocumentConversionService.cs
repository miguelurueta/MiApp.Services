using System.Diagnostics;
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
        public string? StdoutLogPath { get; set; }
        public string? StderrLogPath { get; set; }
        public string? ManifestPath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeDocumentConversionService : IOfficeDocumentConversionService
    {
        private readonly ILogger<OfficeDocumentConversionService> _logger;

        public OfficeDocumentConversionService(ILogger<OfficeDocumentConversionService> logger)
        {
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

            if (mode == "pdfa")
            {
                var unavailable = Fail(request, mode, OfficeJobStatuses.PdfaUnavailable, OfficeErrorCodes.PdfaUnavailable, "PDF/A requiere validador disponible; no se simula exito PDF/A.");
                unavailable.PdfaRequested = true;
                unavailable.PdfaVersion = string.IsNullOrWhiteSpace(request.PdfaVersion) ? "PDF/A" : request.PdfaVersion.Trim();
                await WriteManifestAsync(request, unavailable, cancellationToken);
                return unavailable;
            }

            if (string.IsNullOrWhiteSpace(request.ConverterExecutablePath) || !File.Exists(request.ConverterExecutablePath))
            {
                return Fail(request, mode, OfficeJobStatuses.ConverterUnavailable, OfficeErrorCodes.ConverterUnavailable, "LibreOffice no esta configurado o no existe.");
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
                "pdf" => await ConvertWithLibreOfficeAsync(request, workDir, stdoutPath, stderrPath, cancellationToken),
                "docx" => await ConvertWithLibreOfficeAsync(request, workDir, stdoutPath, stderrPath, cancellationToken),
                _ => Fail(request, mode, OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionFailed, "Modo de conversion Office no soportado.")
            };

            result.StdoutLogPath = File.Exists(stdoutPath) ? stdoutPath : null;
            result.StderrLogPath = File.Exists(stderrPath) ? stderrPath : null;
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

        private async Task<OfficeConversionResult> ConvertWithLibreOfficeAsync(
            OfficeConversionRequest request,
            string workDir,
            string stdoutPath,
            string stderrPath,
            CancellationToken cancellationToken)
        {
            var mode = NormalizeMode(request.OutputDocumentMode);
            var targetExtension = mode == "docx" ? "docx" : "pdf";
            var outputPath = Path.Combine(
                workDir,
                Path.GetFileNameWithoutExtension(request.InputFilePath) + "." + targetExtension);

            var startInfo = new ProcessStartInfo
            {
                FileName = request.ConverterExecutablePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("--headless");
            startInfo.ArgumentList.Add("--nologo");
            startInfo.ArgumentList.Add("--nofirststartwizard");
            startInfo.ArgumentList.Add("--convert-to");
            startInfo.ArgumentList.Add(targetExtension);
            startInfo.ArgumentList.Add("--outdir");
            startInfo.ArgumentList.Add(workDir);
            startInfo.ArgumentList.Add(request.InputFilePath);

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var timeout = TimeSpan.FromSeconds(Math.Max(1, request.TimeoutSeconds));
            var waitTask = process.WaitForExitAsync(cancellationToken);
            var completed = await Task.WhenAny(waitTask, Task.Delay(timeout, cancellationToken));
            if (!ReferenceEquals(completed, waitTask) && !process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await File.WriteAllTextAsync(stderrPath, "LibreOffice conversion timeout.", cancellationToken);
                return Fail(request, mode, OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionTimeout, "La conversion Office excedio el tiempo permitido.");
            }

            var stdout = await stdoutTask;
            var stderr = await stderrTask;
            await File.WriteAllTextAsync(stdoutPath, stdout ?? string.Empty, cancellationToken);
            await File.WriteAllTextAsync(stderrPath, stderr ?? string.Empty, cancellationToken);

            if (process.ExitCode != 0 || !File.Exists(outputPath))
            {
                return Fail(request, mode, OfficeJobStatuses.ConversionFailed, OfficeErrorCodes.ConversionFailed, "LibreOffice no genero el artefacto solicitado.");
            }

            return new OfficeConversionResult
            {
                Success = true,
                Status = OfficeJobStatuses.ConversionCompleted,
                OutputDocumentMode = mode,
                OutputFilePath = outputPath,
                OutputMimeType = mode == "docx"
                    ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                    : "application/pdf"
            };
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
