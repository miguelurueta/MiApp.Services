using System.Diagnostics;
using System.Text.Json;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office
{
    public interface IRespuestaHistoricalLegacyDocConverter
    {
        Task<RespuestaHistoricalLegacyDocConversionResult> ConvertToDocxAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class RespuestaHistoricalLegacyDocConversionResult
    {
        public bool Success { get; set; }
        public string? ConvertedFilePath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string TerminalStatus { get; set; } = RespuestaHistoricalDocumentExtractionStatuses.Failed;
        public string? ArtifactDirectory { get; set; }

        public static RespuestaHistoricalLegacyDocConversionResult Ok(string convertedFilePath, string artifactDirectory)
        {
            return new RespuestaHistoricalLegacyDocConversionResult
            {
                Success = true,
                ConvertedFilePath = convertedFilePath,
                ArtifactDirectory = artifactDirectory
            };
        }

        public static RespuestaHistoricalLegacyDocConversionResult Fail(
            string errorCode,
            string errorMessage,
            string terminalStatus,
            string? artifactDirectory = null)
        {
            return new RespuestaHistoricalLegacyDocConversionResult
            {
                Success = false,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                TerminalStatus = terminalStatus,
                ArtifactDirectory = artifactDirectory
            };
        }
    }

    public sealed class RespuestaHistoricalLibreOfficeDocConverter : IRespuestaHistoricalLegacyDocConverter
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private readonly IOptions<RespuestaHistoricalOfficeExtractionOptions> _options;
        private readonly ILogger<RespuestaHistoricalLibreOfficeDocConverter> _logger;

        public RespuestaHistoricalLibreOfficeDocConverter(
            IOptions<RespuestaHistoricalOfficeExtractionOptions> options,
            ILogger<RespuestaHistoricalLibreOfficeDocConverter> logger)
        {
            _options = options;
            _logger = logger;
        }

        public async Task<RespuestaHistoricalLegacyDocConversionResult> ConvertToDocxAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default)
        {
            var options = _options.Value;
            if (!options.EnableLegacyDocConversion)
            {
                return RespuestaHistoricalLegacyDocConversionResult.Fail(
                    "CTX_HIST_DOC_LEGACY_DOC_CONVERTER_UNAVAILABLE",
                    "Conversion legacy DOC deshabilitada",
                    RespuestaHistoricalDocumentExtractionStatuses.Unsupported);
            }

            if (string.IsNullOrWhiteSpace(options.LibreOfficeExecutablePath)
                || !File.Exists(options.LibreOfficeExecutablePath))
            {
                return RespuestaHistoricalLegacyDocConversionResult.Fail(
                    "CTX_HIST_DOC_LEGACY_DOC_CONVERTER_UNAVAILABLE",
                    "LibreOffice no configurado para conversion DOC",
                    RespuestaHistoricalDocumentExtractionStatuses.Unsupported);
            }

            var artifactRoot = ResolveArtifactRoot(options.ArtifactsRoot);
            var artifactDirectory = Path.Combine(
                artifactRoot,
                "office-conversion",
                DateTime.UtcNow.ToString("yyyyMMdd"),
                SafeSegment(request.OperationId),
                request.DocumentContextId.ToString());

            Directory.CreateDirectory(artifactDirectory);
            await WriteMetadataAsync(request, artifactDirectory, "input-info.json", null, cancellationToken);

            var timeout = TimeSpan.FromSeconds(Math.Clamp(options.ConversionTimeoutSeconds, 1, 600));
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = options.LibreOfficeExecutablePath,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                startInfo.ArgumentList.Add("--headless");
                startInfo.ArgumentList.Add("--convert-to");
                startInfo.ArgumentList.Add("docx");
                startInfo.ArgumentList.Add("--outdir");
                startInfo.ArgumentList.Add(artifactDirectory);
                startInfo.ArgumentList.Add(request.FilePath);

                using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
                var sw = Stopwatch.StartNew();
                process.Start();

                var stdoutTask = process.StandardOutput.ReadToEndAsync(timeoutCts.Token);
                var stderrTask = process.StandardError.ReadToEndAsync(timeoutCts.Token);
                await process.WaitForExitAsync(timeoutCts.Token);
                sw.Stop();

                var output = await stdoutTask;
                var error = await stderrTask;
                var converted = Directory.GetFiles(artifactDirectory, "*.docx", SearchOption.TopDirectoryOnly)
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();

                await WriteMetadataAsync(request, artifactDirectory, "conversion-result.json", new
                {
                    exit_code = process.ExitCode,
                    duration_ms = sw.ElapsedMilliseconds,
                    output_length = output?.Length ?? 0,
                    error_length = error?.Length ?? 0,
                    converted_exists = !string.IsNullOrWhiteSpace(converted)
                }, cancellationToken);

                if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(converted) || !File.Exists(converted))
                {
                    return RespuestaHistoricalLegacyDocConversionResult.Fail(
                        "CTX_HIST_DOC_LEGACY_DOC_CONVERSION_FAILED",
                        "LibreOffice no genero DOCX convertido",
                        RespuestaHistoricalDocumentExtractionStatuses.Failed,
                        artifactDirectory);
                }

                var convertedInfo = new FileInfo(converted);
                if (convertedInfo.Length > options.MaxConvertedFileBytes)
                {
                    return RespuestaHistoricalLegacyDocConversionResult.Fail(
                        "CTX_HIST_DOC_TOO_LARGE",
                        "DOCX convertido excede el tamano maximo permitido",
                        RespuestaHistoricalDocumentExtractionStatuses.Failed,
                        artifactDirectory);
                }

                return RespuestaHistoricalLegacyDocConversionResult.Ok(converted, artifactDirectory);
            }
            catch (OperationCanceledException)
            {
                return RespuestaHistoricalLegacyDocConversionResult.Fail(
                    "CTX_HIST_DOC_LEGACY_DOC_CONVERSION_TIMEOUT",
                    "Timeout de conversion DOC legacy",
                    RespuestaHistoricalDocumentExtractionStatuses.Failed,
                    artifactDirectory);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "RespuestaHistorical legacy DOC conversion failed operationId={OperationId} requestId={RequestId} documentContextId={DocumentContextId} idDocumento={IdDocumento}",
                    request.OperationId,
                    request.RequestId,
                    request.DocumentContextId,
                    request.IdDocumento);

                return RespuestaHistoricalLegacyDocConversionResult.Fail(
                    "CTX_HIST_DOC_LEGACY_DOC_CONVERSION_FAILED",
                    "Conversion DOC legacy fallo",
                    RespuestaHistoricalDocumentExtractionStatuses.Failed,
                    artifactDirectory);
            }
        }

        private static string ResolveArtifactRoot(string configuredRoot)
        {
            var root = string.IsNullOrWhiteSpace(configuredRoot)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "ContextoHistorico", "DocumentExtractionArtifacts")
                : configuredRoot.Trim();

            return Path.GetFullPath(root);
        }

        private static string SafeSegment(string value)
        {
            var chars = value.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_').ToArray();
            return chars.Length == 0 ? Guid.NewGuid().ToString("N") : new string(chars);
        }

        private static Task WriteMetadataAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            string artifactDirectory,
            string fileName,
            object? extra,
            CancellationToken cancellationToken)
        {
            var metadata = new
            {
                extension_original = request.Extension,
                operation_id = request.OperationId,
                document_context_id = request.DocumentContextId,
                id_documento = request.IdDocumento,
                created_at_utc = DateTime.UtcNow,
                extra
            };

            return File.WriteAllTextAsync(
                Path.Combine(artifactDirectory, fileName),
                JsonSerializer.Serialize(metadata, JsonOptions),
                cancellationToken);
        }
    }
}
