using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public sealed class StoragePreindexReader : IStoragePreindexReader
    {
        private readonly ILogger<StoragePreindexReader> _logger;

        public StoragePreindexReader(ILogger<StoragePreindexReader> logger)
        {
            _logger = logger;
        }

        public async Task<StoragePreindexResult> ReadAsync(StoragePreindexFile file)
        {
            if (file == null || !file.Found || string.IsNullOrWhiteSpace(file.SourceFile))
            {
                return new StoragePreindexResult { Found = false };
            }

            if (!File.Exists(file.SourceFile))
            {
                return new StoragePreindexResult { Found = false };
            }

            try
            {
                var values = await File.ReadAllLinesAsync(file.SourceFile);
                var parsed = values
                    .Select(v => v?.Trim())
                    .Where(v => !string.IsNullOrWhiteSpace(v))
                    .Cast<string>()
                    .ToList();

                if (parsed.Count == 0)
                {
                    throw new FormatException("PREINDEX_INVALID_FORMAT");
                }

                _logger.LogInformation(
                    "Preindex encontrado sourceFile={SourceFile} valores={Valores}",
                    Path.GetFileName(file.SourceFile),
                    parsed.Count);

                return new StoragePreindexResult
                {
                    Found = true,
                    SourceFile = file.SourceFile,
                    Values = parsed
                };
            }
            catch (FormatException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error leyendo preindex sourceFile={SourceFile}", file.SourceFile);
                throw new IOException("PREINDEX_READ_ERROR", ex);
            }
        }
    }
}
