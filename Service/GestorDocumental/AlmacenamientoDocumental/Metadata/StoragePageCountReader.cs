using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public sealed class StoragePageCountReader : IStoragePageCountReader
    {
        private static readonly Regex PdfPageRegex = new(@"(?<!s)/Type\s*/Page\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private readonly ILogger<StoragePageCountReader> _logger;

        public StoragePageCountReader(ILogger<StoragePageCountReader> logger)
        {
            _logger = logger;
        }

        public Task<int?> TryReadPageCountAsync(string filePath)
        {
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Archivo no encontrado", filePath);
            }

            var ext = Path.GetExtension(filePath).ToLowerInvariant();

            try
            {
                return Task.FromResult(ext switch
                {
                    ".pdf" => TryReadPdfPageCount(filePath),
                    ".tif" or ".tiff" => TryReadTiffPageCount(filePath),
                    ".jpg" or ".jpeg" or ".png" or ".bmp" or ".gif" => 1,
                    _ => (int?)null
                });
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "No fue posible calcular páginas reales file={file}", Path.GetFileName(filePath));
                return Task.FromResult<int?>(null);
            }
        }

        private static int? TryReadPdfPageCount(string filePath)
        {
            var raw = File.ReadAllText(filePath, Encoding.Latin1);
            var matches = PdfPageRegex.Matches(raw).Count;
            return matches > 0 ? matches : null;
        }

        private static int? TryReadTiffPageCount(string filePath)
        {
            using var fs = File.OpenRead(filePath);
            using var br = new BinaryReader(fs);

            if (fs.Length < 8)
            {
                return null;
            }

            var endian = br.ReadBytes(2);
            var littleEndian = endian[0] == (byte)'I' && endian[1] == (byte)'I';
            var bigEndian = endian[0] == (byte)'M' && endian[1] == (byte)'M';
            if (!littleEndian && !bigEndian)
            {
                return null;
            }

            var marker = ReadUInt16(br, littleEndian);
            if (marker != 42)
            {
                return null;
            }

            var nextIfdOffset = ReadUInt32(br, littleEndian);
            var pages = 0;

            while (nextIfdOffset > 0 && nextIfdOffset < fs.Length && pages < 2048)
            {
                fs.Seek(nextIfdOffset, SeekOrigin.Begin);
                if (fs.Position + 2 > fs.Length)
                {
                    break;
                }

                var entryCount = ReadUInt16(br, littleEndian);
                var tableSize = (long)entryCount * 12;
                if (fs.Position + tableSize + 4 > fs.Length)
                {
                    break;
                }

                fs.Seek(tableSize, SeekOrigin.Current);
                nextIfdOffset = ReadUInt32(br, littleEndian);
                pages++;
            }

            return pages > 0 ? pages : null;
        }

        private static ushort ReadUInt16(BinaryReader br, bool littleEndian)
        {
            var bytes = br.ReadBytes(2);
            if (bytes.Length < 2)
            {
                return 0;
            }

            if (BitConverter.IsLittleEndian != littleEndian)
            {
                Array.Reverse(bytes);
            }

            return BitConverter.ToUInt16(bytes, 0);
        }

        private static uint ReadUInt32(BinaryReader br, bool littleEndian)
        {
            var bytes = br.ReadBytes(4);
            if (bytes.Length < 4)
            {
                return 0;
            }

            if (BitConverter.IsLittleEndian != littleEndian)
            {
                Array.Reverse(bytes);
            }

            return BitConverter.ToUInt32(bytes, 0);
        }
    }
}
