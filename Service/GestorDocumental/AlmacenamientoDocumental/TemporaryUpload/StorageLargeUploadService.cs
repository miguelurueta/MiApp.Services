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
        private readonly IStorageUploadPolicy _policy;
        private readonly StorageUploadOptions _options;
        private readonly ILogger<StorageLargeUploadService> _logger;

        public StorageLargeUploadService(
            IStorageUploadSessionStore sessionStore,
            IStorageUploadPathResolver pathResolver,
            IStorageUploadPolicy? policy,
            IOptions<StorageUploadOptions>? options,
            ILogger<StorageLargeUploadService> logger)
        {
            _sessionStore = sessionStore;
            _pathResolver = pathResolver;
            _logger = logger;
            _options = options?.Value ?? new StorageUploadOptions();
            _policy = policy ?? new StorageUploadPolicy();
        }

        public async Task<StorageUploadInitResult> InitAsync(StorageUploadInitRequestDto request, int usuarioId)
        {
            var extension = _policy.ValidateInitAndNormalizeExtension(request, usuarioId, _options);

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
                HashSha256Esperado = _policy.NormalizeExpectedHash(request.HashSha256Esperado),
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
            _policy.ValidateInProgress(metadata);
            _policy.ValidateChunk(metadata, chunkIndex, totalChunks, contentLength, _options);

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
            _policy.ValidateInProgress(metadata);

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
            try
            {
                _policy.ValidateCompletedFileSize(finalInfo.Length, metadata.TamanoBytesEsperado);
            }
            catch
            {
                File.Delete(tempFinalPath);
                metadata.Estado = StorageTemporaryUploadState.Failed;
                metadata.UpdatedAtUtc = DateTime.UtcNow;
                await _sessionStore.SaveAsync(metadata);
                throw;
            }

            var hash = ToHex(sha256.GetHashAndReset());
            try
            {
                _policy.ValidateCompletedHash(metadata.HashSha256Esperado, hash);
            }
            catch
            {
                File.Delete(tempFinalPath);
                metadata.Estado = StorageTemporaryUploadState.Failed;
                metadata.UpdatedAtUtc = DateTime.UtcNow;
                await _sessionStore.SaveAsync(metadata);
                throw;
            }

            File.Copy(tempFinalPath, finalPath, true);
            File.Delete(tempFinalPath);

            metadata.TamanoBytesRecibido = finalInfo.Length;
            metadata.HashSha256Calculado = hash;
            metadata.Estado = StorageTemporaryUploadState.Completed;
            metadata.CompletedAtUtc = DateTime.UtcNow;
            metadata.UpdatedAtUtc = metadata.CompletedAtUtc.Value;
            await _sessionStore.SaveAsync(metadata);
            CleanupCompletedChunks(rutaTemporalId);
        }

        public async Task CancelAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            metadata.Estado = StorageTemporaryUploadState.Cancelled;
            metadata.UpdatedAtUtc = DateTime.UtcNow;
            await _sessionStore.SaveAsync(metadata);
            await _sessionStore.DeleteAsync(rutaTemporalId);
        }

        public async Task DeleteCompletedAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId)
        {
            var metadata = await GetOwnedSessionOrThrow(rutaTemporalId, archivoTemporalId, usuarioId);
            if (!string.Equals(metadata.Estado, StorageTemporaryUploadState.Completed, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("UPLOAD_NOT_COMPLETED");
            }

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

        private void CleanupCompletedChunks(string rutaTemporalId)
        {
            try
            {
                var firstChunkPath = _pathResolver.GetChunkPath(rutaTemporalId, 0);
                var chunksDir = Path.GetDirectoryName(firstChunkPath);
                if (!string.IsNullOrWhiteSpace(chunksDir) && Directory.Exists(chunksDir))
                {
                    Directory.Delete(chunksDir, true);
                    _logger.LogInformation(
                        "chunks temporales limpiados rutaTemporalId={RutaTemporalId} chunksDir={ChunksDir}",
                        rutaTemporalId,
                        chunksDir);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "No fue posible limpiar chunks completados rutaTemporalId={RutaTemporalId}",
                    rutaTemporalId);
            }
        }

        private static string ToHex(byte[] bytes)
        {
            return Convert.ToHexString(bytes).ToLower(CultureInfo.InvariantCulture);
        }
    }
}

