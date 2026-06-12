using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.IO;
using Microsoft.Extensions.Options;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StoragePathResolver : IStoragePathResolver
    {
        private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();
        private readonly string _tempRoot;

        public StoragePathResolver()
        {
            _tempRoot = Path.Combine(Path.GetTempPath(), "docuarchi", "storage-temp");
        }

        public StoragePathResolver(IOptions<StoragePathOptions>? pathOptions)
            : this()
        {
            if (!string.IsNullOrWhiteSpace(pathOptions?.Value?.Temp))
            {
                _tempRoot = pathOptions.Value.Temp.Trim();
            }
        }

        public string GetStorageRoot(string nombreGabinete)
        {
            ValidateSafeSegment(nombreGabinete, "nombreGabinete");
            return Path.Combine(Path.GetTempPath(), "docuarchi", "storage-engine", nombreGabinete.Trim());
        }

        public string GetFinalFolder(string nombreGabinete, int disco, int carpeta)
        {
            if (disco <= 0 || carpeta <= 0)
            {
                throw new StoragePhysicalException("Disco/Carpeta inválidos para ruta final");
            }

            var storageRoot = GetStorageRoot(nombreGabinete);
            var fullPath = Path.GetFullPath(Path.Combine(storageRoot, $"d{disco}", $"c{carpeta}"));
            EnsureUnderRoot(fullPath, storageRoot);
            return fullPath;
        }

        public string ResolveSafePath(string storageRoot, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(storageRoot))
            {
                throw new StoragePhysicalException("storageRoot requerido");
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                throw new StoragePhysicalException("relativePath requerido");
            }

            if (Path.IsPathRooted(relativePath))
            {
                throw new StoragePhysicalException("relativePath inválido");
            }

            var rootFullPath = Path.GetFullPath(storageRoot.Trim().Replace('/', Path.DirectorySeparatorChar));
            var fullPath = Path.GetFullPath(Path.Combine(rootFullPath, relativePath.Trim()));
            EnsureUnderRoot(fullPath, rootFullPath);
            return fullPath;
        }

        public string GetTemporaryFilePath(string rutaTemporalId, string archivoTemporalId)
        {
            ValidateSafeSegment(rutaTemporalId, "rutaTemporalId");
            ValidateSafeFileId(archivoTemporalId, "archivoTemporalId");

            var tempRoot = _tempRoot;
            var path = Path.GetFullPath(Path.Combine(tempRoot, rutaTemporalId.Trim(), archivoTemporalId.Trim()));
            EnsureUnderRoot(path, tempRoot);
            return path;
        }

        private static void ValidateSafeSegment(string value, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new StoragePhysicalException($"{fieldName} requerido");
            }

            foreach (var c in value.Trim())
            {
                if (!(char.IsLetterOrDigit(c) || c == '-' || c == '_'))
                {
                    throw new StoragePhysicalException($"{fieldName} inválido");
                }
            }
        }

        private static void ValidateSafeFileId(string value, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new StoragePhysicalException($"{fieldName} requerido");
            }

            var trimmed = value.Trim();
            if (trimmed.Contains("..", StringComparison.Ordinal)
                || trimmed.Contains('\\')
                || trimmed.Contains('/'))
            {
                throw new StoragePhysicalException($"{fieldName} inválido");
            }

            foreach (var c in trimmed)
            {
                if (InvalidNameChars.Contains(c))
                {
                    throw new StoragePhysicalException($"{fieldName} inválido");
                }
            }
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new StoragePhysicalException("Path traversal detectado");
            }
        }
    }
}
