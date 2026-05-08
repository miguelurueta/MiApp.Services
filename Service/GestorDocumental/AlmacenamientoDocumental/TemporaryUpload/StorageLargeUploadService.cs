using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public sealed class StorageLargeUploadService : IStorageLargeUploadService
    {
        private readonly IStorageUploadSessionStore _sessionStore;
        private readonly IStorageUploadPathResolver _pathResolver;
        private readonly StorageUploadOptions _options;
        private readonly ILogger<StorageLargeUploadService> _logger;

        public StorageLargeUploadService(
            IStorageUploadSessionStore sessionStore,
            IStorageUploadPathResolver pathResolver,
            IOptions<StorageUploadOptions>? options,
            ILogger<StorageLargeUploadService> logger)
        {
            _sessionStore = sessionStore;
            _pathResolver = pathResolver;
            _logger = logger;
            _options = options?.Value ?? new StorageUploadOptions();
        }

        public async Task<StorageUploadInitResult> InitAsync(StorageUploadInitRequestDto request, int usuarioId)
        {
            if (request == null)
            {
                throw new InvalidOperationException("Request upload requerido");
            }

            if (usuarioId <= 0)
            {
                throw new InvalidOperationException("UsuarioId inválido");
            }

            if (request.TamanoBytes <= 0 || request.TamanoBytes > _options.MaxFileSizeBytes)
            {
                throw new InvalidOperationException("UPLOAD_FILE_TOO_LARGE");
            }

            if (request.NumeroChunks <= 0)
            {
                throw new InvalidOperationException("NumeroChunks inválido");
            }

            var extension = NormalizeExtension(request.Extension);
            ValidateAllowedExtension(extension);

            var rutaTemporalId = $"usr_{usuarioId}_{Guid.NewGuid():N}";
            var archivoTemporalId = $"af_{Guid.NewGuid():N}{extension}";
            var now = DateTime.UtcNow;

            var metadata = new StorageTemporaryUploadMetadata
            {
                RutaTemporalId = rutaTemporalId,
                ArchivoTemporalId = archivoTemporalId,
                UsuarioId = usuarioId,
                NombreOriginal = request.NombreOriginal?.Trim() ?? string.Empty,
                Extension = extension,
                TamanoBytesEsperado = request.TamanoBytes,
                TamanoBytesRecibido = 0,
                HashSha256Esperado = NormalizeHash(request.HashSha256Esperado),
                NumeroChunks = request.NumeroChunks,
                Estado = StorageTemporaryUploadState.InProgress,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };

            await _sessionStore.CreateAsync(metadata);

            _logger.LogInformation(
                "Upload temporal init usuarioId={UsuarioId} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId}",
                usuarioId,
                rutaTemporalId,
                archivoTemporalId);

            return new StorageUploadInitResult
            {
                RutaTemporalId = rutaTemporalId,
                ArchivoTemporalId = archivoTemporalId,
                ChunkSizeBytes = _options.ChunkSizeBytes,
                Estado = StorageTemporaryUploadState.InProgress
            };
        }

        public async Task UploadChunkAsync(
            string rutaTemporalId,
            string archivoTemporalId,
            int chunkIndex,
            int totalChunks,
            long contentLength,
            Stream content,
            int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            ValidateInProgress(metadata);

            if (chunkIndex < 0 || chunkIndex >= metadata.NumeroChunks)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            if (totalChunks != metadata.NumeroChunks)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            if (contentLength <= 0 || contentLength > _options.ChunkSizeBytes)
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            var chunkPath = _pathResolver.GetChunkPath(rutaTemporalId, chunkIndex);
            Directory.CreateDirectory(Path.GetDirectoryName(chunkPath)!);

            var tmpPath = chunkPath + ".tmp";
            long written;
            await using (var write = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 64, useAsync: true))
            {
                await content.CopyToAsync(write);
                written = write.Length;
            }

            if (written != contentLength)
            {
                File.Delete(tmpPath);
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            File.Copy(tmpPath, chunkPath, true);
            File.Delete(tmpPath);

            if (!metadata.ChunksRecibidos.Contains(chunkIndex))
            {
                metadata.ChunksRecibidos.Add(chunkIndex);
                metadata.ChunksRecibidos.Sort();
            }

            metadata.TamanoBytesRecibido = SumChunkBytes(rutaTemporalId, metadata.ChunksRecibidos);
            metadata.UpdatedAtUtc = DateTime.UtcNow;
            await _sessionStore.SaveAsync(metadata);
        }

        public async Task<StorageUploadStatusResult> GetStatusAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            var received = metadata.ChunksRecibidos.Distinct().OrderBy(x => x).ToList();
            var pending = Enumerable.Range(0, metadata.NumeroChunks).Except(received).ToList();

            return new StorageUploadStatusResult
            {
                Estado = metadata.Estado,
                ChunksRecibidos = received,
                ChunksPendientes = pending,
                TamanoRecibidoBytes = metadata.TamanoBytesRecibido
            };
        }

        public async Task CompleteAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            ValidateInProgress(metadata);

            var received = metadata.ChunksRecibidos.Distinct().OrderBy(x => x).ToList();
            if (received.Count != metadata.NumeroChunks)
            {
                throw new InvalidOperationException("UPLOAD_NOT_COMPLETED");
            }

            var finalPath = _pathResolver.GetFinalFilePath(rutaTemporalId, archivoTemporalId);
            var tempFinalPath = finalPath + ".assembling";

            Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);

            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(tempFinalPath, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 64, useAsync: true))
            {
                foreach (var index in received)
                {
                    var chunkPath = _pathResolver.GetChunkPath(rutaTemporalId, index);
                    if (!File.Exists(chunkPath))
                    {
                        throw new InvalidOperationException("UPLOAD_NOT_COMPLETED");
                    }

                    await using var input = new FileStream(chunkPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 64, useAsync: true);
                    var buffer = new byte[1024 * 64];
                    int read;
                    while ((read = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await output.WriteAsync(buffer, 0, read);
                        sha256.AppendData(buffer, 0, read);
                    }
                }
            }

            var finalInfo = new FileInfo(tempFinalPath);
            if (finalInfo.Length != metadata.TamanoBytesEsperado)
            {
                File.Delete(tempFinalPath);
                metadata.Estado = StorageTemporaryUploadState.Failed;
                metadata.UpdatedAtUtc = DateTime.UtcNow;
                await _sessionStore.SaveAsync(metadata);
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }

            var hash = ToHex(sha256.GetHashAndReset());
            if (!string.IsNullOrWhiteSpace(metadata.HashSha256Esperado)
                && !string.Equals(hash, metadata.HashSha256Esperado, StringComparison.OrdinalIgnoreCase))
            {
                File.Delete(tempFinalPath);
                metadata.Estado = StorageTemporaryUploadState.Failed;
                metadata.UpdatedAtUtc = DateTime.UtcNow;
                await _sessionStore.SaveAsync(metadata);
                throw new InvalidOperationException("UPLOAD_HASH_MISMATCH");
            }

            File.Copy(tempFinalPath, finalPath, true);
            File.Delete(tempFinalPath);

            metadata.TamanoBytesRecibido = finalInfo.Length;
            metadata.HashSha256Calculado = hash;
            metadata.Estado = StorageTemporaryUploadState.Completed;
            metadata.CompletedAtUtc = DateTime.UtcNow;
            metadata.UpdatedAtUtc = metadata.CompletedAtUtc.Value;
            await _sessionStore.SaveAsync(metadata);
        }

        public async Task CancelAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            metadata.Estado = StorageTemporaryUploadState.Cancelled;
            metadata.UpdatedAtUtc = DateTime.UtcNow;
            await _sessionStore.SaveAsync(metadata);
            await _sessionStore.DeleteAsync(rutaTemporalId);
        }

        public async Task EnsureCompletedAsync(string rutaTemporalId, IReadOnlyList<string> archivoTemporalIds, int usuarioId)
        {
            if (archivoTemporalIds == null || archivoTemporalIds.Count == 0)
            {
                throw new InvalidOperationException("DOC_TEMP_ID_REQUIRED");
            }

            foreach (var archivoTemporalId in archivoTemporalIds)
            {
                var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
                if (!string.Equals(metadata.Estado, StorageTemporaryUploadState.Completed, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("UPLOAD_NOT_COMPLETED");
                }

                var finalPath = _pathResolver.GetFinalFilePath(rutaTemporalId, archivoTemporalId);
                if (!File.Exists(finalPath))
                {
                    throw new InvalidOperationException("UPLOAD_NOT_COMPLETED");
                }
            }
        }

        private async Task<StorageTemporaryUploadMetadata> GetOwnedSessionOrThrow(
            string rutaTemporalId,
            string archivoTemporalId,
            int usuarioId)
        {
            var metadata = await _sessionStore.GetAsync(rutaTemporalId, archivoTemporalId);
            if (metadata == null)
            {
                throw new InvalidOperationException("UPLOAD_SESSION_NOT_FOUND");
            }

            if (metadata.UsuarioId != usuarioId)
            {
                throw new InvalidOperationException("UPLOAD_ACCESS_DENIED");
            }

            return metadata;
        }

        private static void ValidateInProgress(StorageTemporaryUploadMetadata metadata)
        {
            if (!string.Equals(metadata.Estado, StorageTemporaryUploadState.InProgress, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("UPLOAD_INVALID_CHUNK");
            }
        }

        private void ValidateAllowedExtension(string extension)
        {
            if (_options.AllowedExtensions == null || _options.AllowedExtensions.Length == 0)
            {
                return;
            }

            if (!_options.AllowedExtensions.Any(e => string.Equals(NormalizeExtension(e), extension, StringComparison.OrdinalIgnoreCase)))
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

        private static string? NormalizeHash(string? hash)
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

        private long SumChunkBytes(string rutaTemporalId, IEnumerable<int> chunks)
        {
            long total = 0;
            foreach (var chunk in chunks)
            {
                var path = _pathResolver.GetChunkPath(rutaTemporalId, chunk);
                if (File.Exists(path))
                {
                    total += new FileInfo(path).Length;
                }
            }

            return total;
        }

        private static string ToHex(byte[] bytes)
        {
            return Convert.ToHexString(bytes).ToLower(CultureInfo.InvariantCulture);
        }
    }
}

