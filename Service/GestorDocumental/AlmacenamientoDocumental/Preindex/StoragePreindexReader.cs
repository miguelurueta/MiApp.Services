using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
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
