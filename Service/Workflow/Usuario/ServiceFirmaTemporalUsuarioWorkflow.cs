using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using Microsoft.Extensions.Caching.Memory;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.Usuario;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.Workflow.Usuario
{
    public interface IServiceFirmaTemporalUsuarioWorkflow
    {
        Task<AppResponses<FirmaTemporalUsuarioWorkflowDto?>> SolicitaFirmaTemporalAsync(
            int idUsuarioWorkflow,
            string defaultDbAliasWorkflow);

        bool TryResolveFirmaTemporal(
            string token,
            int idUsuarioWorkflow,
            out string filePath,
            out string contentType,
            out string fileName);
    }

    public sealed class ServiceFirmaTemporalUsuarioWorkflow : IServiceFirmaTemporalUsuarioWorkflow
    {
        private const int MaxSignatureSizeBytes = 5 * 1024 * 1024;
        private const byte TransparencyThreshold = 245;
        private static readonly TimeSpan SignatureTtl = TimeSpan.FromMinutes(15);
        private readonly IUsuarioWorkflowR _usuarioWorkflowRepository;
        private readonly IStorageUploadPathResolver _pathResolver;
        private readonly IMemoryCache _memoryCache;

        public ServiceFirmaTemporalUsuarioWorkflow(
            IUsuarioWorkflowR usuarioWorkflowRepository,
            IStorageUploadPathResolver pathResolver,
            IMemoryCache memoryCache)
        {
            _usuarioWorkflowRepository = usuarioWorkflowRepository;
            _pathResolver = pathResolver;
            _memoryCache = memoryCache;
        }

        public async Task<AppResponses<FirmaTemporalUsuarioWorkflowDto?>> SolicitaFirmaTemporalAsync(
            int idUsuarioWorkflow,
            string defaultDbAliasWorkflow)
        {
            try
            {
                if (idUsuarioWorkflow <= 0)
                {
                    return Validation("IdUsuarioWorkflow", "Claim invalido: IdUsuarioWorkflow");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return Validation("defaulaliaswf", "Claim invalido: defaulaliaswf");
                }

                var firmaResult = await _usuarioWorkflowRepository.SolicitaFirmaUsuarioWorkflowAsync(
                    idUsuarioWorkflow,
                    defaultDbAliasWorkflow.Trim());

                if (!firmaResult.Success)
                {
                    return Validation("IdUsuarioWorkflow", "No se encontro usuario workflow");
                }

                var firmaBytes = firmaResult.Data;
                if (firmaBytes == null || firmaBytes.Length == 0)
                {
                    return Validation("Firma_Usuario", "Usuario workflow no tiene firma configurada");
                }

                if (firmaBytes.Length > MaxSignatureSizeBytes)
                {
                    return Validation("Firma_Usuario", "Firma_Usuario excede el tamano permitido");
                }

                var format = DetectFormat(firmaBytes);
                if (format == null)
                {
                    return Validation("Firma_Usuario", "Formato de firma no soportado");
                }

                var normalizedPng = NormalizeWithTransparency(firmaBytes);
                if (normalizedPng == null || normalizedPng.Length == 0)
                {
                    return Validation("Firma_Usuario", "No fue posible procesar transparencia de la firma");
                }

                var tempRoot = _pathResolver.GetTempRoot();
                var signaturesRoot = Path.GetFullPath(Path.Combine(tempRoot, "signatures"));
                EnsureUnderRoot(signaturesRoot, tempRoot);
                Directory.CreateDirectory(signaturesRoot);

                var fileName = BuildFileName(idUsuarioWorkflow, ".png");
                var fullPath = Path.GetFullPath(Path.Combine(signaturesRoot, fileName));
                EnsureUnderRoot(fullPath, tempRoot);

                await File.WriteAllBytesAsync(fullPath, normalizedPng);

                var token = Guid.NewGuid().ToString("N");
                var expiresAtUtc = DateTime.UtcNow.Add(SignatureTtl);
                var cacheEntry = new SignatureFileCacheEntry(
                    idUsuarioWorkflow,
                    fullPath,
                    "image/png",
                    fileName,
                    expiresAtUtc);

                _memoryCache.Set(
                    BuildCacheKey(token),
                    cacheEntry,
                    new MemoryCacheEntryOptions
                    {
                        AbsoluteExpiration = new DateTimeOffset(expiresAtUtc)
                    }.RegisterPostEvictionCallback((_, value, _, _) =>
                    {
                        if (value is SignatureFileCacheEntry expiredEntry)
                        {
                            TryDeleteSignatureFile(expiredEntry.FullPath, tempRoot);
                        }
                    }));

                var dto = new FirmaTemporalUsuarioWorkflowDto
                {
                    IdUsuarioWorkflow = idUsuarioWorkflow,
                    FileName = fileName,
                    ContentType = "image/png",
                    RelativePath = $"signatures/{fileName}",
                    UrlTemporal = $"/api/workflow/usuarios/firma-temporal/download/{token}",
                    ExpiresAt = expiresAtUtc
                };

                return new AppResponses<FirmaTemporalUsuarioWorkflowDto?>
                {
                    success = true,
                    message = "YES",
                    data = dto,
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<FirmaTemporalUsuarioWorkflowDto?>
                {
                    success = false,
                    message = "Error obteniendo firma temporal workflow",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "firmaTemporalWorkflow",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        public bool TryResolveFirmaTemporal(
            string token,
            int idUsuarioWorkflow,
            out string filePath,
            out string contentType,
            out string fileName)
        {
            try
            {
                filePath = string.Empty;
                contentType = string.Empty;
                fileName = string.Empty;

                if (idUsuarioWorkflow <= 0 || string.IsNullOrWhiteSpace(token))
                {
                    return false;
                }

                if (!_memoryCache.TryGetValue(BuildCacheKey(token), out SignatureFileCacheEntry? cacheEntry)
                    || cacheEntry == null)
                {
                    return false;
                }

                if (cacheEntry.IdUsuarioWorkflow != idUsuarioWorkflow)
                {
                    return false;
                }

                if (cacheEntry.ExpiresAtUtc <= DateTime.UtcNow)
                {
                    return false;
                }

                if (!File.Exists(cacheEntry.FullPath))
                {
                    return false;
                }

                filePath = cacheEntry.FullPath;
                contentType = cacheEntry.ContentType;
                fileName = cacheEntry.FileName;
                return true;
            }
            catch
            {
                filePath = string.Empty;
                contentType = string.Empty;
                fileName = string.Empty;
                return false;
            }
        }

        private static AppResponses<FirmaTemporalUsuarioWorkflowDto?> Validation(string field, string message)
        {
            return new AppResponses<FirmaTemporalUsuarioWorkflowDto?>
            {
                success = false,
                message = message,
                data = null,
                meta = new AppMeta { Status = "validation" },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }

        private static string BuildFileName(int idUsuarioWorkflow, string extension)
        {
            var safeExt = extension.StartsWith(".") ? extension : "." + extension;
            return $"firma_workflow_{idUsuarioWorkflow}_{DateTime.UtcNow:yyyyMMddHHmmss}_{Guid.NewGuid():N}{safeExt}";
        }

        private static string BuildCacheKey(string token)
        {
            return $"workflow-signature:{token.Trim()}";
        }

        private static bool TryDeleteSignatureFile(string fullPath, string tempRoot)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(fullPath) || string.IsNullOrWhiteSpace(tempRoot))
                {
                    return false;
                }

                var root = Path.GetFullPath(tempRoot);
                var signaturesRoot = Path.GetFullPath(Path.Combine(root, "signatures"));
                var candidate = Path.GetFullPath(fullPath);

                EnsureUnderRoot(signaturesRoot, root);
                EnsureUnderRoot(candidate, signaturesRoot);

                var fileName = Path.GetFileName(candidate);
                if (!fileName.StartsWith("firma_workflow_", StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(Path.GetExtension(fileName), ".png", StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                if (!File.Exists(candidate))
                {
                    return false;
                }

                File.Delete(candidate);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static (string Extension, string ContentType)? DetectFormat(byte[] bytes)
        {
            if (bytes.Length >= 8
                && bytes[0] == 0x89
                && bytes[1] == 0x50
                && bytes[2] == 0x4E
                && bytes[3] == 0x47
                && bytes[4] == 0x0D
                && bytes[5] == 0x0A
                && bytes[6] == 0x1A
                && bytes[7] == 0x0A)
            {
                return (".png", "image/png");
            }

            if (bytes.Length >= 3
                && bytes[0] == 0xFF
                && bytes[1] == 0xD8
                && bytes[2] == 0xFF)
            {
                return (".jpg", "image/jpeg");
            }

            if (bytes.Length >= 2
                && bytes[0] == 0x42
                && bytes[1] == 0x4D)
            {
                return (".bmp", "image/bmp");
            }

            return null;
        }

        private static byte[]? NormalizeWithTransparency(byte[] sourceBytes)
        {
            try
            {
                using var inputStream = new MemoryStream(sourceBytes);
                using var source = Image.FromStream(inputStream, false, false);
                using var normalized = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppArgb);

                using (var graphics = Graphics.FromImage(normalized))
                {
                    graphics.DrawImage(source, 0, 0, source.Width, source.Height);
                }

                for (var x = 0; x < normalized.Width; x++)
                {
                    for (var y = 0; y < normalized.Height; y++)
                    {
                        var pixel = normalized.GetPixel(x, y);
                        if (pixel.R >= TransparencyThreshold
                            && pixel.G >= TransparencyThreshold
                            && pixel.B >= TransparencyThreshold)
                        {
                            normalized.SetPixel(x, y, Color.FromArgb(0, pixel.R, pixel.G, pixel.B));
                        }
                    }
                }

                using var outputStream = new MemoryStream();
                normalized.Save(outputStream, ImageFormat.Png);
                return outputStream.ToArray();
            }
            catch
            {
                return null;
            }
        }

        private static void EnsureUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Path traversal detectado");
            }
        }

        private sealed record SignatureFileCacheEntry(
            int IdUsuarioWorkflow,
            string FullPath,
            string ContentType,
            string FileName,
            DateTime ExpiresAtUtc);
    }
}
