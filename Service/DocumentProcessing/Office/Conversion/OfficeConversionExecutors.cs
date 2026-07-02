using System.Diagnostics;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Office.Conversion
{
    public interface IOfficeDocumentConverter
    {
        Task<OfficeDocumentConverterResult> ConvertAsync(
            OfficeDocumentConverterRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficePdfaValidator
    {
        Task<OfficePdfaValidationResult> ValidateAsync(
            OfficePdfaValidationRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeDocumentConverterRequest
    {
        public string InputFilePath { get; set; } = string.Empty;
        public string OutputDirectory { get; set; } = string.Empty;
        public string OutputDocumentMode { get; set; } = "pdf";
        public string ConverterExecutablePath { get; set; } = string.Empty;
        public string StdoutLogPath { get; set; } = string.Empty;
        public string StderrLogPath { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 60;
    }

    public sealed class OfficeDocumentConverterResult
    {
        public bool Success { get; set; }
        public string? OutputFilePath { get; set; }
        public string? OutputMimeType { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficePdfaValidationRequest
    {
        public string InputPdfPath { get; set; } = string.Empty;
        public string PdfaVersion { get; set; } = "PDF/A";
        public string ReportPath { get; set; } = string.Empty;
    }

    public sealed class OfficePdfaValidationResult
    {
        public bool IsAvailable { get; set; }
        public bool IsValid { get; set; }
        public string? ReportPath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class LibreOfficeDocumentConverter : IOfficeDocumentConverter
    {
        public async Task<OfficeDocumentConverterResult> ConvertAsync(
            OfficeDocumentConverterRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.ConverterExecutablePath) || !File.Exists(request.ConverterExecutablePath))
            {
                return Fail(OfficeErrorCodes.ConverterUnavailable, "LibreOffice no esta configurado o no existe.");
            }

            Directory.CreateDirectory(request.OutputDirectory);
            var mode = NormalizeMode(request.OutputDocumentMode);
            var targetExtension = mode == "docx" ? "docx" : "pdf";
            var outputPath = Path.Combine(
                request.OutputDirectory,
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
            startInfo.ArgumentList.Add(request.OutputDirectory);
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
                await File.WriteAllTextAsync(request.StderrLogPath, "LibreOffice conversion timeout.", cancellationToken);
                return Fail(OfficeErrorCodes.ConversionTimeout, "La conversion Office excedio el tiempo permitido.");
            }

            await File.WriteAllTextAsync(request.StdoutLogPath, await stdoutTask ?? string.Empty, cancellationToken);
            await File.WriteAllTextAsync(request.StderrLogPath, await stderrTask ?? string.Empty, cancellationToken);

            if (process.ExitCode != 0 || !File.Exists(outputPath))
            {
                return Fail(OfficeErrorCodes.ConversionFailed, "LibreOffice no genero el artefacto solicitado.");
            }

            return new OfficeDocumentConverterResult
            {
                Success = true,
                OutputFilePath = outputPath,
                OutputMimeType = targetExtension == "docx"
                    ? "application/vnd.openxmlformats-officedocument.wordprocessingml.document"
                    : "application/pdf"
            };
        }

        private static OfficeDocumentConverterResult Fail(string code, string message)
        {
            return new OfficeDocumentConverterResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }

        private static string NormalizeMode(string? mode)
        {
            return string.IsNullOrWhiteSpace(mode) ? "pdf" : mode.Trim().ToLowerInvariant();
        }
    }

    public sealed class ExternalProcessOfficePdfaValidator : IOfficePdfaValidator
    {
        private readonly RespuestaHistoricalOfficeExtractionOptions _options;

        public ExternalProcessOfficePdfaValidator(IOptions<RespuestaHistoricalOfficeExtractionOptions> options)
        {
            _options = options?.Value ?? new RespuestaHistoricalOfficeExtractionOptions();
        }

        public async Task<OfficePdfaValidationResult> ValidateAsync(
            OfficePdfaValidationRequest request,
            CancellationToken cancellationToken = default)
        {
            var executablePath = _options.PdfaValidation.ExecutablePath;
            if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            {
                return new OfficePdfaValidationResult
                {
                    IsAvailable = false,
                    IsValid = false,
                    ErrorCode = OfficeErrorCodes.PdfaUnavailable,
                    ErrorMessage = "Validador PDF/A no configurado."
                };
            }

            Directory.CreateDirectory(Path.GetDirectoryName(request.ReportPath) ?? Path.GetTempPath());
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add(request.InputPdfPath);

            using var process = new Process { StartInfo = startInfo };
            process.Start();
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var timeout = TimeSpan.FromSeconds(Math.Max(1, _options.PdfaValidation.TimeoutSeconds));
            var waitTask = process.WaitForExitAsync(cancellationToken);
            var completed = await Task.WhenAny(waitTask, Task.Delay(timeout, cancellationToken));
            if (!ReferenceEquals(completed, waitTask) && !process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await File.WriteAllTextAsync(request.ReportPath, "PDF/A validation timeout.", cancellationToken);
                return Invalid(request.ReportPath, OfficeErrorCodes.PdfaValidationFailed, "La validacion PDF/A excedio el tiempo permitido.");
            }

            var report = (await stdoutTask ?? string.Empty) + Environment.NewLine + (await stderrTask ?? string.Empty);
            await File.WriteAllTextAsync(request.ReportPath, report, cancellationToken);
            if (process.ExitCode != 0)
            {
                return Invalid(request.ReportPath, OfficeErrorCodes.PdfaValidationFailed, "El validador PDF/A rechazo el documento.");
            }

            return new OfficePdfaValidationResult
            {
                IsAvailable = true,
                IsValid = true,
                ReportPath = request.ReportPath
            };
        }

        private static OfficePdfaValidationResult Invalid(string reportPath, string code, string message)
        {
            return new OfficePdfaValidationResult
            {
                IsAvailable = true,
                IsValid = false,
                ReportPath = reportPath,
                ErrorCode = code,
                ErrorMessage = message
            };
        }
    }
}
