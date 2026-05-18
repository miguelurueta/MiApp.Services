using System.Drawing;
using System.Drawing.Imaging;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using DrawingImage = System.Drawing.Image;

namespace MiApp.Services.Service.GestorDocumental.Documentos.PdfTools
{
    public interface ITifToPdfConverterService
    {
        Task<string> BuildTemporaryPdfFromTiffAsync(string nombreGabinete, long idDocumento, IReadOnlyList<string> sourceFiles);
    }

    public sealed class TifToPdfConverterService : ITifToPdfConverterService
    {
        private readonly IStorageUploadPathResolver _uploadPathResolver;

        public TifToPdfConverterService(IStorageUploadPathResolver uploadPathResolver)
        {
            _uploadPathResolver = uploadPathResolver;
        }

        public async Task<string> BuildTemporaryPdfFromTiffAsync(string nombreGabinete, long idDocumento, IReadOnlyList<string> sourceFiles)
        {
            try
            {
                if (sourceFiles == null || sourceFiles.Count == 0)
                {
                    throw new InvalidOperationException("No hay archivos TIFF para conversión");
                }

                var pages = ExtractTiffPagesAsPng(sourceFiles);
                if (pages.Count == 0)
                {
                    throw new InvalidOperationException("No fue posible extraer páginas de TIFF");
                }

                QuestPDF.Settings.License = LicenseType.Community;

                var tempRoot = _uploadPathResolver.GetTempRoot();
                var outputDir = Path.GetFullPath(Path.Combine(tempRoot, "pdftools", nombreGabinete, idDocumento.ToString(), DateTime.UtcNow.ToString("yyyyMMddHHmmss")));
                EnsureUnderRoot(outputDir, tempRoot);
                Directory.CreateDirectory(outputDir);

                var outputFileName = $"DIG{idDocumento:D8}_tif2pdf_{Guid.NewGuid():N}.pdf";
                var outputPath = Path.GetFullPath(Path.Combine(outputDir, outputFileName));
                EnsureUnderRoot(outputPath, tempRoot);

                await using var stream = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                Document.Create(container =>
                {
                    foreach (var pageBytes in pages)
                    {
                        container.Page(page =>
                        {
                            page.Size(PageSizes.A4);
                            page.Margin(8);
                            page.Content().AlignCenter().AlignMiddle().Image(pageBytes, ImageScaling.FitArea);
                        });
                    }
                }).GeneratePdf(stream);

                return outputPath;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"BuildTemporaryPdfFromTiffAsync error: {ex.Message}", ex);
            }
        }

        private static List<byte[]> ExtractTiffPagesAsPng(IReadOnlyList<string> sourceFiles)
        {
            var pages = new List<byte[]>();
            try
            {
                foreach (var file in sourceFiles)
                {
                    if (!File.Exists(file))
                    {
                        continue;
                    }

                    using var image = DrawingImage.FromFile(file);
                    var frameDimension = ResolveFrameDimension(image);
                    var frameCount = frameDimension == null ? 1 : image.GetFrameCount(frameDimension);

                    if (frameDimension == null)
                    {
                        pages.Add(RenderToPng(image));
                        continue;
                    }

                    for (var i = 0; i < frameCount; i++)
                    {
                        image.SelectActiveFrame(frameDimension, i);
                        pages.Add(RenderToPng(image));
                    }
                }

                return pages;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException($"ExtractTiffPagesAsPng error: {ex.Message}", ex);
            }
        }

        private static FrameDimension? ResolveFrameDimension(DrawingImage image)
        {
            try
            {
                if (image.FrameDimensionsList.Length == 0)
                {
                    return null;
                }

                foreach (var guid in image.FrameDimensionsList)
                {
                    var dimension = new FrameDimension(guid);
                    if (image.GetFrameCount(dimension) > 1)
                    {
                        return dimension;
                    }
                }

                return new FrameDimension(image.FrameDimensionsList[0]);
            }
            catch
            {
                return null;
            }
        }

        private static byte[] RenderToPng(DrawingImage image)
        {
            using var bitmap = new Bitmap(image);
            using var stream = new MemoryStream();
            bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return stream.ToArray();
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Path traversal detectado");
            }
        }
    }
}