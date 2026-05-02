using System;
using System.Collections.Generic;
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

        public async Task<StoragePreindexResult> ReadAsync(StorageContext context)
        {
            var fileId = context.ArchivosTemporales.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(fileId))
            {
                return new StoragePreindexResult { Found = false };
            }

            if (!IsSafeSegment(context.RutaTemporalId) || !IsSafeSegment(fileId))
            {
                throw new InvalidOperationException("PREINDEX_PATH_INVALID");
            }

            var basePath = Path.Combine(Path.GetTempPath(), "docuarchi", "storage-preindex", context.RutaTemporalId);
            var txtPath = Path.Combine(basePath, fileId + ".txt");
            var xmlsPath = Path.Combine(basePath, fileId + ".xmls");

            var sourceFile = File.Exists(txtPath) ? txtPath : (File.Exists(xmlsPath) ? xmlsPath : null);
            if (sourceFile == null)
            {
                return new StoragePreindexResult { Found = false };
            }

            try
            {
                var values = await File.ReadAllLinesAsync(sourceFile);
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
                    "Preindex encontrado requestId={RequestId} sourceFile={SourceFile} valores={Valores}",
                    context.RequestId,
                    Path.GetFileName(sourceFile),
                    parsed.Count);

                return new StoragePreindexResult
                {
                    Found = true,
                    SourceFile = sourceFile,
                    Values = parsed
                };
            }
            catch (FormatException)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error leyendo preindex requestId={RequestId}", context.RequestId);
                throw new IOException("PREINDEX_READ_ERROR", ex);
            }
        }

        private static bool IsSafeSegment(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            foreach (var c in value)
            {
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
