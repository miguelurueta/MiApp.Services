using System;
using System.Linq;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public sealed class StorageUploadPolicy : IStorageUploadPolicy
    {
        public string ValidateInitAndNormalizeExtension(StorageUploadInitRequestDto request, int usuarioId, StorageUploadOptions options)
        {
            if (request == null)
            {
                throw new InvalidOperationException("Request upload requerido");
            }

            if (usuarioId <= 0)
            {
                throw new InvalidOperationException("UsuarioId inválido");
            }

            if (request.TamanoBytes <= 0 || request.TamanoBytes > options.MaxFileSizeBytes)
            {
                throw new InvalidOperationException("UPLOAD_FILE_TOO_LARGE");
            }

            if (request.NumeroChunks <= 0)
            {
                throw new InvalidOperationException("NumeroChunks inválido");
            }

            var extension = NormalizeExtension(request.Extension);
            ValidateAllowedExtension(extension, options);
            return extension;
        }

        public string? NormalizeExpectedHash(string? hash)
        {
            if (string.IsNullOrWhiteSpace(hash))
            {
                return null;
            }

            var value = hash.Trim().ToLowerInvariant();
            foreach (var c in value)
            {
                if (!Uri.IsHexDigit(c))
                {
                    throw new InvalidOperationException("UPLOAD_HASH_MISMATCH");
                }
            }

            return value;
        }

        public void ValidateInProgress(StorageTemporaryUploadMetadata metadata)
        {
            if (!string.Equals(metadata.Estado, StorageTemporaryUploadState.InProgress, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }
        }

        public void ValidateChunk(StorageTemporaryUploadMetadata metadata, int chunkIndex, int totalChunks, long contentLength, StorageUploadOptions options)
        {
            if (chunkIndex < 0 || chunkIndex >= metadata.NumeroChunks)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            if (totalChunks != metadata.NumeroChunks)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            if (contentLength <= 0 || contentLength > options.ChunkSizeBytes)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }
        }

        public void ValidateCompletedFileSize(long length, long expectedLength)
        {
            if (length != expectedLength)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }
        }

        public void ValidateCompletedHash(string? expectedHash, string actualHash)
        {
            if (!string.IsNullOrWhiteSpace(expectedHash)
                && !string.Equals(actualHash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("UPLOAD_HASH_MISMATCH");
            }
        }

        private static void ValidateAllowedExtension(string extension, StorageUploadOptions options)
        {
            if (options.AllowedExtensions == null || options.AllowedExtensions.Length == 0)
            {
                return;
            }

            if (!options.AllowedExtensions.Any(e => string.Equals(NormalizeExtension(e), extension, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidOperationException("UPLOAD_EXTENSION_NOT_ALLOWED");
            }
        }

        private static string NormalizeExtension(string extension)
        {
            var value = extension?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException("UPLOAD_EXTENSION_NOT_ALLOWED");
            }

            if (!value.StartsWith('.'))
            {
                value = "." + value;
            }

            return value.ToLowerInvariant();
        }
    }
}
