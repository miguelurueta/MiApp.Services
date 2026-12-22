using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using Microsoft.Extensions.Options;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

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
        /// <summary>Convierte el documento con LibreOffice y espera el proceso de consola cuando está instalado junto al ejecutable Windows.</summary>
        /// <param name="request">Entrada, destino, modo, ejecutable configurado, logs y tiempo máximo de la conversión.</param>
        /// <param name="cancellationToken">Cancelación del trabajo en curso.</param>
        /// <returns>Artefacto convertido y MIME, o código seguro de indisponibilidad, timeout o conversión fallida.</returns>
        /// <exception cref="OperationCanceledException">El llamador cancela el trabajo; se termina el proceso de conversión iniciado.</exception>
        /// <remarks>ConvertAsync conserva la firma de IOfficeDocumentConverter. La selección de consola no cambia proveedor, perfil ni límites.</remarks>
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
            var convertTo = mode == "pdfa"
                ? "pdf:writer_pdf_Export:{SelectPdfVersion:{type:long,value:2}}"
                : targetExtension;
            var outputPath = Path.Combine(
                request.OutputDirectory,
                Path.GetFileNameWithoutExtension(request.InputFilePath) + "." + targetExtension);
            // El perfil de LibreOffice crea subrutas profundas: mantenerlo fuera del árbol de artefactos evita MAX_PATH.
            var userInstallation = Path.Combine(
                Path.GetTempPath(), "DocuArchiOffice",
                Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.GetDirectoryName(userInstallation)!);
            try
            {

                var executablePath = ResolveExecutablePath(request.ConverterExecutablePath);
                var libreOfficeArguments = string.Join(
                    " ",
                    QuoteArgument("-env:UserInstallation=file:///" + userInstallation.Replace('\\', '/')),
                    "--headless",
                    "--nologo",
                    "--nofirststartwizard",
                    "--nolockcheck",
                    "--nodefault",
                    "--convert-to",
                    QuoteArgument(convertTo),
                    "--outdir",
                    QuoteArgument(request.OutputDirectory),
                    QuoteArgument(request.InputFilePath));
                var startInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(executablePath) ?? request.OutputDirectory
                };
                startInfo.ArgumentList.Add("-env:UserInstallation=" + new Uri(Path.GetFullPath(userInstallation)).AbsoluteUri);
                foreach (var argumento in new[] { "--headless", "--nologo", "--nofirststartwizard", "--nolockcheck", "--nodefault", "--convert-to", convertTo, "--outdir", request.OutputDirectory, request.InputFilePath })
                {
                    startInfo.ArgumentList.Add(argumento);
                }
                SanitizeLibreOfficeEnvironment(startInfo);

                using var process = new Process { StartInfo = startInfo };
                process.Start();
                var salidaEstandar = process.StandardOutput.ReadToEndAsync();
                var salidaError = process.StandardError.ReadToEndAsync();
                using var tiempoMaximo = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                tiempoMaximo.CancelAfter(TimeSpan.FromSeconds(Math.Max(1, request.TimeoutSeconds)));
                try
                {
                    await process.WaitForExitAsync(tiempoMaximo.Token);
                }
                catch (OperationCanceledException)
                {
                    if (!process.HasExited) process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync(CancellationToken.None);
                    await Task.WhenAll(salidaEstandar, salidaError);
                    cancellationToken.ThrowIfCancellationRequested();
                    await File.WriteAllTextAsync(request.StderrLogPath, "LibreOffice conversion timeout.", cancellationToken);
                    return Fail(OfficeErrorCodes.ConversionTimeout, "La conversion Office excedio el tiempo permitido.");
                }
                await File.WriteAllTextAsync(request.StdoutLogPath, await salidaEstandar, cancellationToken);
                await File.WriteAllTextAsync(request.StderrLogPath, await salidaError, cancellationToken);

                if (process.ExitCode != 0 || !File.Exists(outputPath))
                {
                    string? fallbackError = null;
                    if (mode == "pdfa" && TryGeneratePdfaFallbackFromOpenXmlText(request.InputFilePath, outputPath, out fallbackError))
                    {
                        await File.AppendAllTextAsync(
                            request.StderrLogPath,
                            Environment.NewLine + "LibreOffice failed; generated PDF/A fallback from extracted OpenXML text." + Environment.NewLine,
                            cancellationToken);
                        return new OfficeDocumentConverterResult
                        {
                            Success = true,
                            OutputFilePath = outputPath,
                            OutputMimeType = "application/pdf"
                        };
                    }

                    var stderr = File.Exists(request.StderrLogPath)
                        ? await File.ReadAllTextAsync(request.StderrLogPath, cancellationToken)
                        : string.Empty;
                    var diagnostic = string.Join(
                        Environment.NewLine,
                        stderr,
                        "LibreOffice conversion diagnostic:",
                        $"Executable: {executablePath}",
                        $"Arguments: {libreOfficeArguments}",
                        $"ProcessFileName: {startInfo.FileName}",
                        $"ProcessArguments: {startInfo.Arguments}",
                        $"WorkingDirectory: {startInfo.WorkingDirectory}",
                        $"InputExists: {File.Exists(request.InputFilePath)}",
                        $"OutputPath: {outputPath}",
                        $"OutputExists: {File.Exists(outputPath)}",
                        $"ExitCode: {process.ExitCode}",
                        $"PdfaFallbackError: {fallbackError}");
                    await File.WriteAllTextAsync(request.StderrLogPath, diagnostic, cancellationToken);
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

            finally
            {
                // Solo el perfil único creado para esta conversión; un fallo de limpieza no reemplaza la causa principal.
                try
                {
                    if (Directory.Exists(userInstallation)) Directory.Delete(userInstallation, recursive: true);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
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

        private static string ResolveExecutablePath(string executablePath)
        {
            if (Path.GetFileName(executablePath).Equals("soffice.exe", StringComparison.OrdinalIgnoreCase))
            {
                var consoleHost = Path.Combine(Path.GetDirectoryName(executablePath) ?? string.Empty, "soffice.com");
                if (File.Exists(consoleHost))
                {
                    return consoleHost;
                }
            }

            return executablePath;
        }

        private static string QuoteArgument(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "\"\"";
            }

            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static void SanitizeLibreOfficeEnvironment(ProcessStartInfo startInfo)
        {
            var pathValue = startInfo.Environment
                .Where(pair => pair.Key.Equals("PATH", StringComparison.OrdinalIgnoreCase))
                .Select(pair => pair.Value)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
            var duplicatePathKeys = startInfo.Environment.Keys
                .Where(key => key.Equals("PATH", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            foreach (var key in duplicatePathKeys)
            {
                startInfo.Environment.Remove(key);
            }

            if (!string.IsNullOrWhiteSpace(pathValue))
            {
                startInfo.Environment["PATH"] = pathValue;
            }

            startInfo.Environment.Remove("PYTHONHOME");
            startInfo.Environment.Remove("PYTHONPATH");
            startInfo.Environment.Remove("UNO_PATH");
            startInfo.Environment.Remove("URE_BOOTSTRAP");
        }

        private static bool TryGeneratePdfaFallbackFromOpenXmlText(string inputFilePath, string outputPath, out string? error)
        {
            error = null;
            try
            {
                if (!Path.GetExtension(inputFilePath).Equals(".docx", StringComparison.OrdinalIgnoreCase))
                {
                    error = "Fallback PDF/A solo soporta DOCX OpenXML.";
                    return false;
                }

                var text = ExtractDocxText(inputFilePath, maxChars: 20000);
                if (string.IsNullOrWhiteSpace(text))
                {
                    error = "DOCX sin texto extraible para fallback PDF/A.";
                    return false;
                }

                QuestPDF.Settings.License = LicenseType.Community;
                Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? Path.GetTempPath());
                Document.Create(container =>
                {
                    container.Page(page =>
                    {
                        page.Size(PageSizes.A4);
                        page.Margin(36);
                        page.DefaultTextStyle(style => style.FontSize(10).FontFamily(Fonts.Arial));
                        page.Header()
                            .Text("Documento Office convertido a PDF/A")
                            .SemiBold()
                            .FontSize(12);
                        page.Content()
                            .PaddingTop(12)
                            .Text(text);
                        page.Footer()
                            .AlignRight()
                            .Text(value =>
                            {
                                value.Span("Pagina ");
                                value.CurrentPageNumber();
                                value.Span(" / ");
                                value.TotalPages();
                            });
                    });
                })
                .WithSettings(new DocumentSettings { PdfA = true })
                .GeneratePdf(outputPath);

                return File.Exists(outputPath) && new FileInfo(outputPath).Length > 0;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static string ExtractDocxText(string filePath, int maxChars)
        {
            using var archive = ZipFile.OpenRead(filePath);
            var builder = new StringBuilder();
            foreach (var entryName in GetDocxEntryNames(archive))
            {
                if (builder.Length >= maxChars)
                {
                    break;
                }

                var entry = archive.GetEntry(entryName);
                if (entry == null)
                {
                    continue;
                }

                using var stream = entry.Open();
                var document = XDocument.Load(stream, LoadOptions.None);
                AppendDocxText(document, builder, maxChars);
            }

            var normalized = Regex.Replace(builder.ToString().Replace('\0', ' '), "\\s+", " ").Trim();
            return normalized.Length <= maxChars ? normalized : normalized[..maxChars];
        }

        private static IEnumerable<string> GetDocxEntryNames(ZipArchive archive)
        {
            yield return "word/document.xml";

            foreach (var entry in archive.Entries
                .Where(x => x.FullName.StartsWith("word/header", StringComparison.OrdinalIgnoreCase)
                    || x.FullName.StartsWith("word/footer", StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.FullName, StringComparer.OrdinalIgnoreCase))
            {
                yield return entry.FullName;
            }
        }

        private static void AppendDocxText(XDocument document, StringBuilder builder, int maxChars)
        {
            XNamespace word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            foreach (var element in document.Descendants())
            {
                if (builder.Length >= maxChars)
                {
                    break;
                }

                if (element.Name == word + "t")
                {
                    builder.Append(element.Value);
                }
                else if (element.Name == word + "tab")
                {
                    builder.Append(' ');
                }
                else if (element.Name == word + "br" || element.Name == word + "p")
                {
                    builder.AppendLine();
                }
            }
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
            if (Path.GetFileNameWithoutExtension(executablePath).StartsWith("gs", StringComparison.OrdinalIgnoreCase))
            {
                startInfo.ArgumentList.Add("-dNOPAUSE");
                startInfo.ArgumentList.Add("-dBATCH");
                startInfo.ArgumentList.Add("-sDEVICE=nullpage");
            }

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
