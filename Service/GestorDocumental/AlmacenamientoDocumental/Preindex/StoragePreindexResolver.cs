using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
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
    public sealed class StoragePreindexResolver : IStoragePreindexResolver
    {
        public StoragePreindexFile Resolve(StorageContext context)
        {
            var command = context.Command ?? throw new InvalidOperationException("PREINDEX_PATH_INVALID");
            if (!IsSafeSegment(command.RutaTemporalId))
            {
                throw new InvalidOperationException("PREINDEX_PATH_INVALID");
            }

            var fileId = context.ArchivosTemporales.FirstOrDefault();
            var nombreDocumentoBase = Path.GetFileNameWithoutExtension(command.NombreDocumento)?.Trim();
            var legacyCandidate = BuildLegacyPreindexCandidate(command.NombreDocumento);

            var candidates = new[] { fileId, nombreDocumentoBase, legacyCandidate }
                .Where(v => !string.IsNullOrWhiteSpace(v))
                .Select(v => v!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (candidates.Count == 0)
            {
                return new StoragePreindexFile { Found = false };
            }

            var basePath = Path.Combine(Path.GetTempPath(), "docuarchi", "storage-preindex", command.RutaTemporalId);
            foreach (var candidate in candidates)
            {
                if (!IsSafeSegment(candidate))
                {
                    continue;
                }

                var txtPath = Path.Combine(basePath, candidate + ".txt");
                if (File.Exists(txtPath))
                {
                    return new StoragePreindexFile { Found = true, SourceFile = txtPath };
                }

                var xmlsPath = Path.Combine(basePath, candidate + ".xmls");
                if (File.Exists(xmlsPath))
                {
                    return new StoragePreindexFile { Found = true, SourceFile = xmlsPath };
                }
            }

            return new StoragePreindexFile { Found = false };
        }

        private static string? BuildLegacyPreindexCandidate(string? nombreDocumento)
        {
            if (string.IsNullOrWhiteSpace(nombreDocumento))
            {
                return null;
            }

            var baseName = Path.GetFileNameWithoutExtension(nombreDocumento)?.Trim() ?? string.Empty;
            var left8 = baseName.Length > 8 ? baseName[..8] : baseName;
            var numeric = new string(left8.Where(char.IsDigit).ToArray());
            if (string.IsNullOrWhiteSpace(numeric))
            {
                return null;
            }

            if (!long.TryParse(numeric, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
            {
                return null;
            }

            return parsed.ToString("00000000", CultureInfo.InvariantCulture);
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
