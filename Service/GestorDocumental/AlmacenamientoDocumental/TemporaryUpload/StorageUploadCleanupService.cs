using System;
using System.IO;
using System.Linq;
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
                if (!info.Name.StartsWith("usr_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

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

            removed += CleanupExpiredPreparedPdfs(root, ttl, now);
            removed += CleanupExpiredSignatureFiles(root, ttl, now);
            return Task.FromResult(removed);
        }

        private int CleanupExpiredPreparedPdfs(string root, TimeSpan ttl, DateTime now)
        {
            var preparedRoot = Path.Combine(root, "replacement-prepared");
            if (!Directory.Exists(preparedRoot))
            {
                return 0;
            }

            var removed = 0;
            foreach (var requestDir in Directory
                .EnumerateDirectories(preparedRoot, "*", SearchOption.AllDirectories)
                .OrderByDescending(x => x.Length)
                .ToArray())
            {
                var info = new DirectoryInfo(requestDir);
                if (!LooksLikeRequestId(info.Name) || now - info.LastWriteTimeUtc <= ttl)
                {
                    continue;
                }

                try
                {
                    Directory.Delete(requestDir, true);
                    removed++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No fue posible limpiar PDF preparado temporal {Dir}", requestDir);
                }
            }

            return removed;
        }

        private int CleanupExpiredSignatureFiles(string root, TimeSpan ttl, DateTime now)
        {
            var signaturesRoot = Path.Combine(root, "signatures");
            if (!Directory.Exists(signaturesRoot))
            {
                return 0;
            }

            var removed = 0;
            foreach (var signatureFile in Directory.EnumerateFiles(
                signaturesRoot,
                "firma_workflow_*.png",
                SearchOption.TopDirectoryOnly))
            {
                var info = new FileInfo(signatureFile);
                if (!LooksLikeSignatureFile(info.Name) || now - info.LastWriteTimeUtc <= ttl)
                {
                    continue;
                }

                try
                {
                    File.Delete(signatureFile);
                    removed++;
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "No fue posible limpiar firma temporal workflow {File}", signatureFile);
                }
            }

            return removed;
        }

        private static bool LooksLikeRequestId(string value)
        {
            return value.Length == 32 && value.All(Uri.IsHexDigit);
        }

        private static bool LooksLikeSignatureFile(string value)
        {
            return value.StartsWith("firma_workflow_", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Path.GetExtension(value), ".png", StringComparison.OrdinalIgnoreCase);
        }
    }
}
