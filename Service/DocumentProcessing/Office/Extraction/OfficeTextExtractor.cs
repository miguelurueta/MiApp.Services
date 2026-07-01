using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ClosedXML.Excel;
using MiApp.Services.Service.DocumentProcessing.Office.Conversion;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Office.Extraction
{
    public interface IOfficeTextExtractor
    {
        Task<OfficeTextExtractionResult> ExtractAsync(
            OfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeTextExtractor : IOfficeTextExtractor
    {
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);
        private static readonly IReadOnlySet<string> WordExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "docx",
            "docm",
            "dotx",
            "dotm"
        };
        private static readonly IReadOnlySet<string> ExcelExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "xlsx",
            "xlsm"
        };
        private static readonly IReadOnlySet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "txt",
            "csv",
            "tsv"
        };
        private static readonly IReadOnlySet<string> LegacyExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "doc",
            "rtf",
            "xls",
            "ppt"
        };

        private readonly IOfficeLegacyConverter _legacyConverter;
        private readonly ILogger<OfficeTextExtractor> _logger;

        public OfficeTextExtractor(
            IOfficeLegacyConverter legacyConverter,
            ILogger<OfficeTextExtractor> logger)
        {
            _legacyConverter = legacyConverter;
            _logger = logger;
        }

        public async Task<OfficeTextExtractionResult> ExtractAsync(
            OfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default)
        {
            var extension = NormalizeExtension(request.Extension);
            try
            {
                if (WordExtensions.Contains(extension))
                {
                    return ExtractDocx(request.FilePath, request.MaxChars, "OpenXmlDirect");
                }

                if (ExcelExtensions.Contains(extension))
                {
                    return ExtractXlsx(request.FilePath, request.MaxChars);
                }

                if (TextExtensions.Contains(extension))
                {
                    return await ExtractTextAsync(request.FilePath, request.MaxChars, extension, cancellationToken);
                }

                if (LegacyExtensions.Contains(extension))
                {
                    return await ExtractLegacyAsync(request, cancellationToken);
                }

                return OfficeTextExtractionResult.Fail(
                    OfficeErrorCodes.UnsupportedExtension,
                    "Extension no soportada para extraccion Office.",
                    OfficeJobStatuses.Unsupported);
            }
            catch (InvalidDataException)
            {
                return OfficeTextExtractionResult.Fail(
                    OfficeErrorCodes.ExtractionFailed,
                    "Documento Office corrupto o no compatible.",
                    OfficeJobStatuses.Failed);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Office extraction failed operationId={OperationId} requestId={RequestId} stableSourceId={StableSourceId} extension={Extension}",
                    request.OperationId,
                    request.RequestId,
                    request.StableSourceId,
                    request.Extension);

                return OfficeTextExtractionResult.Fail(
                    OfficeErrorCodes.ExtractionFailed,
                    "No fue posible extraer texto Office.",
                    OfficeJobStatuses.Failed);
            }
        }

        private static OfficeTextExtractionResult ExtractDocx(string filePath, int maxChars, string provider)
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
                var document = XDocument.Load(stream, System.Xml.Linq.LoadOptions.None);
                AppendDocxText(document, builder, maxChars);
            }

            var normalized = Normalize(builder.ToString(), maxChars, out var truncated);
            return OfficeTextExtractionResult.Ok(normalized, provider, pageCount: 1, textWasTruncated: truncated);
        }

        private static OfficeTextExtractionResult ExtractXlsx(string filePath, int maxChars)
        {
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

            var normalized = Normalize(builder.ToString(), maxChars, out var truncated);
            return OfficeTextExtractionResult.Ok(
                normalized,
                "ClosedXmlDirect",
                sheetCount: workbook.Worksheets.Count,
                textWasTruncated: truncated);
        }

        private static async Task<OfficeTextExtractionResult> ExtractTextAsync(
            string filePath,
            int maxChars,
            string extension,
            CancellationToken cancellationToken)
        {
            await using var stream = File.OpenRead(filePath);
            using var reader = new StreamReader(
                stream,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false),
                detectEncodingFromByteOrderMarks: true,
                bufferSize: 4096,
                leaveOpen: false);

            var buffer = new char[Math.Max(1, maxChars + 1)];
            var read = await reader.ReadBlockAsync(buffer.AsMemory(0, buffer.Length), cancellationToken);
            var raw = new string(buffer, 0, Math.Min(read, maxChars));
            var normalized = Normalize(raw, maxChars, out var truncated);
            return OfficeTextExtractionResult.Ok(
                normalized,
                extension is "csv" or "tsv" ? "DelimitedTextDirect" : "PlainTextDirect",
                textWasTruncated: truncated || read > maxChars);
        }

        private async Task<OfficeTextExtractionResult> ExtractLegacyAsync(
            OfficeTextExtractionRequest request,
            CancellationToken cancellationToken)
        {
            var conversion = await _legacyConverter.ConvertToDocxAsync(request, cancellationToken);
            if (!conversion.Success || string.IsNullOrWhiteSpace(conversion.ConvertedFilePath))
            {
                return OfficeTextExtractionResult.Fail(
                    conversion.ErrorCode ?? OfficeErrorCodes.LegacyConverterUnavailable,
                    conversion.ErrorMessage ?? "Conversor legacy no disponible.",
                    conversion.TerminalStatus,
                    "LibreOfficeHeadless");
            }

            var result = ExtractDocx(conversion.ConvertedFilePath, request.MaxChars, "LibreOfficeHeadless");
            result.UsedLegacyConversion = true;
            result.ConvertedFilePath = conversion.ConvertedFilePath;
            return result;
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

        private static string Normalize(string text, int maxChars, out bool truncated)
        {
            truncated = false;
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            var normalized = WhitespaceRegex.Replace(text.Replace('\0', ' '), " ").Trim();
            if (normalized.Length <= maxChars)
            {
                return normalized;
            }

            truncated = true;
            return normalized[..maxChars];
        }

        private static string NormalizeExtension(string extension)
        {
            var value = extension.Trim().ToLowerInvariant();
            return value.StartsWith(".", StringComparison.Ordinal) ? value[1..] : value;
        }
    }
}
