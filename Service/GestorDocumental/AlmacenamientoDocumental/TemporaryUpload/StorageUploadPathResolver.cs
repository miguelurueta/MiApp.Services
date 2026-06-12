using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.IO;
using System.Linq;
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

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public sealed class StorageUploadPathResolver : IStorageUploadPathResolver
    {
        private static readonly char[] InvalidNameChars = Path.GetInvalidFileNameChars();
        private readonly string _tempRoot;

        public StorageUploadPathResolver(IOptions<StoragePathOptions>? pathOptions = null)
        {
            var configured = pathOptions?.Value?.Temp?.Trim();
            _tempRoot = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "docuarchi", "storage-temp")
                : configured;
        }

        public string GetTempRoot()
        {
            return Path.GetFullPath(_tempRoot);
        }

        public string GetSessionRoot(string rutaTemporalId)
        {
            ValidateSafeSegment(rutaTemporalId, nameof(rutaTemporalId));
            var root = GetTempRoot();
            var sessionRoot = Path.GetFullPath(Path.Combine(root, rutaTemporalId.Trim()));
            EnsureUnderRoot(sessionRoot, root);
            return sessionRoot;
        }

        public string GetChunkPath(string rutaTemporalId, int chunkIndex)
        {
            if (chunkIndex < 0)
            {
                throw new StoragePhysicalException("chunkIndex inválido");
            }

            var chunksRoot = Path.Combine(GetSessionRoot(rutaTemporalId), "chunks");
            var fileName = $"{chunkIndex:D8}.part";
            return Path.Combine(chunksRoot, fileName);
        }

        public string GetMetadataPath(string rutaTemporalId)
        {
            return Path.Combine(GetSessionRoot(rutaTemporalId), "session.json");
        }

        public string GetFinalFilePath(string rutaTemporalId, string archivoTemporalId)
        {
            ValidateSafeFileId(archivoTemporalId, nameof(archivoTemporalId));
            return Path.Combine(GetSessionRoot(rutaTemporalId), archivoTemporalId.Trim());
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

            if (trimmed.Any(c => InvalidNameChars.Contains(c)))
            {
                throw new StoragePhysicalException($"{fieldName} inválido");
            }
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new StoragePhysicalException("Path traversal detectado");
            }
        }
    }
}
