using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public sealed class StorageUploadCleanupService : IStorageUploadCleanupService
    {
        private readonly IStorageUploadPathResolver _pathResolver;
        private readonly StorageUploadOptions _options;
        private readonly ILogger<StorageUploadCleanupService> _logger;

        public StorageUploadCleanupService(
            IStorageUploadPathResolver pathResolver,
            IOptions<StorageUploadOptions>? options,
            ILogger<StorageUploadCleanupService> logger)
        {
            _pathResolver = pathResolver;
            _options = options?.Value ?? new StorageUploadOptions();
            _logger = logger;
        }

        public Task<int> CleanupExpiredAsync()
        {
            var root = _pathResolver.GetTempRoot();
            if (!Directory.Exists(root))
            {
                return Task.FromResult(0);
            }

            var ttl = TimeSpan.FromMinutes(_options.TtlMinutes <= 0 ? 1440 : _options.TtlMinutes);
            var now = DateTime.UtcNow;
            var removed = 0;

            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var info = new DirectoryInfo(dir);
                if (now - info.LastWriteTimeUtc > ttl)
                {
                    try
                    {
                        Directory.Delete(dir, true);
                        removed++;
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "No fue posible limpiar sesión temporal {Dir}", dir);
                    }
                }
            }

            return Task.FromResult(removed);
        }
    }
}
