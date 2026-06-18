using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using Microsoft.Extensions.Logging;
using System.Text;
using PdfPageSize = iText.Kernel.Geom.PageSize;

namespace MiApp.Services.Service.GestorDocumental.Documentos.PdfTools
{
    public interface IPdfPageReplacementService
    {
        Task<PdfPageReplacementResult> ReplacePagesWithPdfPagesAsync(
            PdfPageReplacementCommand command,
            CancellationToken cancellationToken = default);
    }

    public sealed class PdfPageReplacementService : IPdfPageReplacementService
    {
        private readonly ILogger<PdfPageReplacementService>? _logger;

        public PdfPageReplacementService(ILogger<PdfPageReplacementService>? logger = null)
        {
            _logger = logger;
        }

        public Task<PdfPageReplacementResult> ReplacePagesWithPdfPagesAsync(
            PdfPageReplacementCommand command,
            CancellationToken cancellationToken = default)
        {
            try
            {
                ValidateCommand(command);
                cancellationToken.ThrowIfCancellationRequested();

                var replacements = command.Pages.ToDictionary(x => x.PageNumber);
                Directory.CreateDirectory(Path.GetDirectoryName(command.OutputPdfPath)!);

                if (File.Exists(command.OutputPdfPath))
                {
                    File.Delete(command.OutputPdfPath);
                }

                using var source = new PdfDocument(new PdfReader(
                    command.SourcePdfPath,
                    BuildReaderProperties(command.OriginalPdfPassword)));
                var totalPages = source.GetNumberOfPages();
                if (totalPages <= 0)
                {
                    throw new InvalidOperationException("El PDF original no contiene paginas");
                }

                foreach (var item in command.Pages)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (item.PageNumber > totalPages)
                    {
                        throw new InvalidOperationException($"PageNumber fuera de rango: {item.PageNumber}");
                    }

                    ValidateSinglePagePdf(item.AnnotatedSinglePagePdfPath, item.PageNumber);
                }

                using (var output = new PdfDocument(new PdfWriter(
                    command.OutputPdfPath,
                    BuildWriterProperties(command.OriginalPdfPassword))))
                {
                    for (var pageNumber = 1; pageNumber <= totalPages; pageNumber++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (replacements.TryGetValue(pageNumber, out var replacement))
                        {
                            CopyReplacementPageFittedToOriginalSize(source, output, replacement, pageNumber);
                            continue;
                        }

                        source.CopyPagesTo(pageNumber, pageNumber, output);
                    }
                }

                var outputSize = new FileInfo(command.OutputPdfPath).Length;
                return Task.FromResult(new PdfPageReplacementResult
                {
                    TotalPages = totalPages,
                    PagesReplaced = command.Pages.Select(x => x.PageNumber).OrderBy(x => x).ToArray(),
                    OutputSizeBytes = outputSize
                });
            }
            catch (Exception ex) when (ex is not InvalidOperationException)
            {
                throw new InvalidOperationException($"ReplacePagesWithPdfPagesAsync error: {ex.Message}", ex);
            }
        }

        private void CopyReplacementPageFittedToOriginalSize(
            PdfDocument source,
            PdfDocument output,
            PdfPageReplacementItem replacement,
            int pageNumber)
        {
            using var annotated = new PdfDocument(new PdfReader(replacement.AnnotatedSinglePagePdfPath));

            var originalPage = source.GetPage(pageNumber);
            var originalPageSize = originalPage.GetPageSize();
            var originalPageSizeWithRotation = originalPage.GetPageSizeWithRotation();
            var originalRotation = originalPage.GetRotation();
            var annotatedPage = annotated.GetPage(1);
            var annotatedPageSize = annotatedPage.GetPageSize();
            var annotatedPageSizeWithRotation = annotatedPage.GetPageSizeWithRotation();
            var form = annotatedPage.CopyAsFormXObject(output);
            var outputPage = output.AddNewPage(new PdfPageSize(originalPageSize));
            CopyOriginalPageGeometry(originalPage, outputPage, output);
            outputPage.SetRotation(originalRotation);
            var canvas = new PdfCanvas(outputPage);
            var outputPageSize = outputPage.GetPageSize();
            var outputPageSizeWithRotation = outputPage.GetPageSizeWithRotation();

            _logger?.LogDebug(
                "Replacing annotated PDF page {PageNumber}. Original={OriginalWidth}x{OriginalHeight} rotated={OriginalRotatedWidth}x{OriginalRotatedHeight} rotation={OriginalRotation}; Annotated={AnnotatedWidth}x{AnnotatedHeight} rotated={AnnotatedRotatedWidth}x{AnnotatedRotatedHeight} rotation={AnnotatedRotation}; Output={OutputWidth}x{OutputHeight} rotated={OutputRotatedWidth}x{OutputRotatedHeight}",
                pageNumber,
                originalPageSize.GetWidth(),
                originalPageSize.GetHeight(),
                originalPageSizeWithRotation.GetWidth(),
                originalPageSizeWithRotation.GetHeight(),
                originalRotation,
                annotatedPageSize.GetWidth(),
                annotatedPageSize.GetHeight(),
                annotatedPageSizeWithRotation.GetWidth(),
                annotatedPageSizeWithRotation.GetHeight(),
                annotatedPage.GetRotation(),
                outputPageSize.GetWidth(),
                outputPageSize.GetHeight(),
                outputPageSizeWithRotation.GetWidth(),
                outputPageSizeWithRotation.GetHeight());

            var scaleX = originalPageSize.GetWidth() / annotatedPageSize.GetWidth();
            var scaleY = originalPageSize.GetHeight() / annotatedPageSize.GetHeight();
            canvas.AddXObjectWithTransformationMatrix(
                form,
                scaleX,
                0,
                0,
                scaleY,
                originalPageSize.GetLeft(),
                originalPageSize.GetBottom());
        }

        private static void CopyOriginalPageGeometry(PdfPage originalPage, PdfPage outputPage, PdfDocument outputDocument)
        {
            var sourceDictionary = originalPage.GetPdfObject();
            var outputDictionary = outputPage.GetPdfObject();

            CopyPageBox(sourceDictionary, outputDictionary, outputDocument, PdfName.MediaBox);
            CopyPageBox(sourceDictionary, outputDictionary, outputDocument, PdfName.CropBox);
            CopyPageBox(sourceDictionary, outputDictionary, outputDocument, PdfName.TrimBox);
            CopyPageBox(sourceDictionary, outputDictionary, outputDocument, PdfName.BleedBox);
            CopyPageBox(sourceDictionary, outputDictionary, outputDocument, PdfName.ArtBox);
        }

        private static void CopyPageBox(
            PdfDictionary sourceDictionary,
            PdfDictionary outputDictionary,
            PdfDocument outputDocument,
            PdfName boxName)
        {
            var box = sourceDictionary.GetAsArray(boxName);
            if (box != null)
            {
                outputDictionary.Put(boxName, box.CopyTo(outputDocument));
            }
        }

        private static void ValidateCommand(PdfPageReplacementCommand command)
        {
            if (command == null)
            {
                throw new InvalidOperationException("Command requerido");
            }

            if (string.IsNullOrWhiteSpace(command.SourcePdfPath))
            {
                throw new InvalidOperationException("SourcePdfPath requerido");
            }

            if (!File.Exists(command.SourcePdfPath))
            {
                throw new FileNotFoundException("PDF original no existe", command.SourcePdfPath);
            }

            if (string.IsNullOrWhiteSpace(command.OutputPdfPath))
            {
                throw new InvalidOperationException("OutputPdfPath requerido");
            }

            if (Path.GetFullPath(command.SourcePdfPath).Equals(
                Path.GetFullPath(command.OutputPdfPath),
                StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("OutputPdfPath no puede ser igual a SourcePdfPath");
            }

            if (command.Pages == null || command.Pages.Count == 0)
            {
                throw new InvalidOperationException("Pages requerido");
            }

            var duplicates = command.Pages
                .GroupBy(x => x.PageNumber)
                .Where(x => x.Count() > 1)
                .Select(x => x.Key)
                .ToArray();
            if (duplicates.Length > 0)
            {
                throw new InvalidOperationException($"PageNumber duplicado: {string.Join(",", duplicates)}");
            }

            foreach (var item in command.Pages)
            {
                if (item.PageNumber <= 0)
                {
                    throw new InvalidOperationException("PageNumber debe ser mayor a cero");
                }

                if (string.IsNullOrWhiteSpace(item.AnnotatedSinglePagePdfPath))
                {
                    throw new InvalidOperationException("AnnotatedSinglePagePdfPath requerido");
                }

                if (!File.Exists(item.AnnotatedSinglePagePdfPath))
                {
                    throw new FileNotFoundException("PDF temporal anotado no existe", item.AnnotatedSinglePagePdfPath);
                }
            }
        }

        private static void ValidateSinglePagePdf(string filePath, int pageNumber)
        {
            try
            {
                using var annotated = new PdfDocument(new PdfReader(filePath));
                var pageCount = annotated.GetNumberOfPages();
                if (pageCount != 1)
                {
                    throw new InvalidOperationException($"El PDF temporal para PageNumber {pageNumber} debe contener exactamente una pagina");
                }
            }
            catch (Exception ex) when (ex is not InvalidOperationException)
            {
                throw new InvalidOperationException($"PDF temporal invalido para PageNumber {pageNumber}: {ex.Message}", ex);
            }
        }

        private static ReaderProperties BuildReaderProperties(string? password)
        {
            var properties = new ReaderProperties();
            if (!string.IsNullOrWhiteSpace(password))
            {
                properties.SetPassword(Encoding.UTF8.GetBytes(password));
            }

            return properties;
        }

        private static WriterProperties BuildWriterProperties(string? password)
        {
            var properties = new WriterProperties();
            if (!string.IsNullOrWhiteSpace(password))
            {
                var passwordBytes = Encoding.UTF8.GetBytes(password);
                properties.SetStandardEncryption(
                    passwordBytes,
                    passwordBytes,
                    EncryptionConstants.ALLOW_PRINTING,
                    EncryptionConstants.ENCRYPTION_AES_128);
            }

            return properties;
        }
    }

    public sealed class PdfPageReplacementCommand
    {
        public required string SourcePdfPath { get; init; }
        public required string OutputPdfPath { get; init; }
        public string? OriginalPdfPassword { get; init; }
        public required IReadOnlyList<PdfPageReplacementItem> Pages { get; init; }
    }

    public sealed class PdfPageReplacementItem
    {
        public int PageNumber { get; init; }
        public required string AnnotatedSinglePagePdfPath { get; init; }
    }

    public sealed class PdfPageReplacementResult
    {
        public int TotalPages { get; init; }
        public IReadOnlyList<int> PagesReplaced { get; init; } = Array.Empty<int>();
        public long OutputSizeBytes { get; init; }
    }
}
