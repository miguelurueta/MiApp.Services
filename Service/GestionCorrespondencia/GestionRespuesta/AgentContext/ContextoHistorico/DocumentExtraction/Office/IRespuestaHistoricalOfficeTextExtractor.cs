using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ClosedXML.Excel;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office
{
    public interface IRespuestaHistoricalOfficeTextExtractor
    {
        Task<RespuestaHistoricalOfficeTextExtractionResult> ExtractAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class RespuestaHistoricalOfficeTextExtractor : IRespuestaHistoricalOfficeTextExtractor
    {
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);
        private readonly IRespuestaHistoricalLegacyDocConverter _legacyDocConverter;
        private readonly IOptions<RespuestaHistoricalOfficeExtractionOptions> _options;
        private readonly ILogger<RespuestaHistoricalOfficeTextExtractor> _logger;

        public RespuestaHistoricalOfficeTextExtractor(
            IRespuestaHistoricalLegacyDocConverter legacyDocConverter,
            IOptions<RespuestaHistoricalOfficeExtractionOptions> options,
            ILogger<RespuestaHistoricalOfficeTextExtractor> logger)
        {
            _legacyDocConverter = legacyDocConverter;
            _options = options;
            _logger = logger;
        }

        public async Task<RespuestaHistoricalOfficeTextExtractionResult> ExtractAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default)
        {
            var extension = request.Extension.ToLowerInvariant();
            try
            {
                return extension switch
                {
                    ".docx" => ExtractDocx(request.FilePath, request.MaxChars),
                    ".xlsx" => ExtractXlsx(request.FilePath, request.MaxChars),
                    ".doc" => await ExtractLegacyDocAsync(request, cancellationToken),
                    _ => RespuestaHistoricalOfficeTextExtractionResult.Fail(
                        "CTX_HIST_DOC_UNSUPPORTED_EXTENSION",
                        "Extension no soportada para extraccion Office",
                        RespuestaHistoricalDocumentExtractionStatuses.Unsupported)
                };
            }
            catch (InvalidDataException)
            {
                return RespuestaHistoricalOfficeTextExtractionResult.Fail(
                    "CTX_HIST_DOC_OFFICE_DOCX_READER_FAILED",
                    "Documento Office corrupto o no compatible",
                    RespuestaHistoricalDocumentExtractionStatuses.Failed);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "RespuestaHistorical office extraction failed operationId={OperationId} requestId={RequestId} stableSourceId={StableSourceId} extension={Extension}",
                    request.OperationId,
                    request.RequestId,
                    request.StableSourceId,
                    request.Extension);

                var code = extension == ".xlsx"
                    ? "CTX_HIST_DOC_OFFICE_XLSX_READER_FAILED"
                    : "CTX_HIST_DOC_OFFICE_DOCX_READER_FAILED";

                return RespuestaHistoricalOfficeTextExtractionResult.Fail(
                    code,
                    "No fue posible extraer texto Office",
                    RespuestaHistoricalDocumentExtractionStatuses.Failed);
            }
        }

        private RespuestaHistoricalOfficeTextExtractionResult ExtractDocx(string filePath, int maxChars)
        {
            if (!_options.Value.EnableDocxExtraction)
            {
                return RespuestaHistoricalOfficeTextExtractionResult.Fail(
                    "CTX_HIST_DOC_UNSUPPORTED_EXTENSION",
                    "Extraccion DOCX deshabilitada",
                    RespuestaHistoricalDocumentExtractionStatuses.Unsupported);
            }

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
                var document = XDocument.Load(stream, System.Xml.Linq.LoadOptions.None);
                AppendDocxText(document, builder, maxChars);
            }

            return RespuestaHistoricalOfficeTextExtractionResult.Ok(Normalize(builder.ToString(), maxChars), 1);
        }

        private RespuestaHistoricalOfficeTextExtractionResult ExtractXlsx(string filePath, int maxChars)
        {
            if (!_options.Value.EnableXlsxExtraction)
            {
                return RespuestaHistoricalOfficeTextExtractionResult.Fail(
                    "CTX_HIST_DOC_UNSUPPORTED_EXTENSION",
                    "Extraccion XLSX deshabilitada",
                    RespuestaHistoricalDocumentExtractionStatuses.Unsupported);
            }

            var builder = new StringBuilder();
            using var workbook = new XLWorkbook(filePath);
            foreach (var worksheet in workbook.Worksheets.Take(25))
            {
                if (builder.Length >= maxChars)
                {
                    break;
                }

                builder.AppendLine($"Hoja: {worksheet.Name}");
                var range = worksheet.RangeUsed();
                if (range == null)
                {
                    continue;
                }

                foreach (var row in range.RowsUsed().Take(500))
                {
                    var values = row.CellsUsed()
                        .Take(100)
                        .Select(cell => cell.GetFormattedString())
                        .Where(value => !string.IsNullOrWhiteSpace(value));
                    var line = string.Join(" | ", values);
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        builder.AppendLine(line);
                    }

                    if (builder.Length >= maxChars)
                    {
                        break;
                    }
                }
            }

            return RespuestaHistoricalOfficeTextExtractionResult.Ok(Normalize(builder.ToString(), maxChars), workbook.Worksheets.Count);
        }

        private async Task<RespuestaHistoricalOfficeTextExtractionResult> ExtractLegacyDocAsync(
            RespuestaHistoricalOfficeTextExtractionRequest request,
            CancellationToken cancellationToken)
        {
            var conversion = await _legacyDocConverter.ConvertToDocxAsync(request, cancellationToken);
            if (!conversion.Success || string.IsNullOrWhiteSpace(conversion.ConvertedFilePath))
            {
                return RespuestaHistoricalOfficeTextExtractionResult.Fail(
                    conversion.ErrorCode ?? "CTX_HIST_DOC_LEGACY_DOC_CONVERSION_FAILED",
                    conversion.ErrorMessage ?? "Conversion DOC legacy fallo",
                    conversion.TerminalStatus);
            }

            try
            {
                return ExtractDocx(conversion.ConvertedFilePath, request.MaxChars);
            }
            finally
            {
                if (_options.Value.CleanupArtifacts
                    && !string.IsNullOrWhiteSpace(conversion.ArtifactDirectory)
                    && Directory.Exists(conversion.ArtifactDirectory))
                {
                    Directory.Delete(conversion.ArtifactDirectory, recursive: true);
                }
            }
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

        private static string Normalize(string text, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var normalized = WhitespaceRegex.Replace(text.Replace('\0', ' '), " ").Trim();
            return normalized.Length > maxChars ? normalized[..maxChars] : normalized;
        }
    }
}
