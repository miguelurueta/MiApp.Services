using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.VisualizacionDocumento;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.Documentos.PdfTools;
using System.Globalization;

namespace MiApp.Services.Service.GestorDocumental.Documentos.VisualizacionDocumento
{
    public interface IVisualizacionDocumentoService
    {
        Task<AppResponses<VisualizacionDocumentoResponseDto?>> ResolveAsync(VisualizacionDocumentoRequestDto request, string defaultDbAlias, int usuarioId);

        bool TryResolveDownload(string token, int usuarioId, out string filePath, out string contentType, out string fileName);
    }

    public sealed class VisualizacionDocumentoService : IVisualizacionDocumentoService
    {
        private const string OriginOriginal = "ORIGINAL";
        private const string OriginTifToPdf = "TIF_TO_PDF";
        private static readonly TimeSpan DownloadTtl = TimeSpan.FromMinutes(15);

        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IStoragePathResolver _pathResolver;
        private readonly ITifToPdfConverterService _tifToPdfConverter;
        private readonly IMemoryCache _memoryCache;
        private readonly ILogger<VisualizacionDocumentoService> _logger;

        public VisualizacionDocumentoService(
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IStoragePathResolver pathResolver,
            ITifToPdfConverterService tifToPdfConverter,
            IMemoryCache memoryCache,
            ILogger<VisualizacionDocumentoService> logger)
        {
            _locationRepository = locationRepository;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _pathResolver = pathResolver;
            _tifToPdfConverter = tifToPdfConverter;
            _memoryCache = memoryCache;
            _logger = logger;
        }

        public async Task<AppResponses<VisualizacionDocumentoResponseDto?>> ResolveAsync(VisualizacionDocumentoRequestDto request, string defaultDbAlias, int usuarioId)
        {
            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaulalias", "Claim invalido: defaulalias");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioid", "Claim invalido: usuarioid");
                }

                if (string.IsNullOrWhiteSpace(request.NombreGabinete))
                {
                    return Validation("NombreGabinete", "NombreGabinete requerido");
                }

                if (request.IdDocumento <= 0)
                {
                    return Validation("IdDocumento", "IdDocumento inválido");
                }

                var nombreGabinete = request.NombreGabinete.Trim();
                var alias = defaultDbAlias.Trim();

                var location = await _locationRepository.GetLocationByIdAsync(nombreGabinete, request.IdDocumento, alias);
                if (location == null)
                {
                    return Validation("IdDocumento", "No existe documento en gabinete");
                }

                var route = await _routeRepository.GetRouteAsync(nombreGabinete, alias);
                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    return Validation("NombreGabinete", "No existe ruta de almacenamiento para el gabinete");
                }

                var folder = _folderPolicy.ResolveFolder(route.RutaAlmacenamiento, nombreGabinete, location.Disco, location.Carpeta);
                var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                var finalFolder = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);
                if (!Directory.Exists(finalFolder))
                {
                    return Validation("storage", "No existe carpeta física del documento");
                }

                var files = ResolveDocumentFiles(finalFolder, request.IdDocumento, location.Paginas);
                if (files.Count == 0)
                {
                    return Validation("storage", "No se encontró documento físico");
                }

                var primaryFile = files[0];
                var primaryExt = Path.GetExtension(primaryFile).ToLowerInvariant();
                var isTifFlow = primaryExt is ".tif" or ".tiff" || files.Any(IsLegacyTifSidecarFile);

                string resolvedFilePath;
                string resolvedContentType;
                string origin;

                if (isTifFlow)
                {
                    resolvedFilePath = await _tifToPdfConverter.BuildTemporaryPdfFromTiffAsync(nombreGabinete, request.IdDocumento, files);
                    resolvedContentType = "application/pdf";
                    origin = OriginTifToPdf;
                }
                else
                {
                    resolvedFilePath = primaryFile;
                    resolvedContentType = ResolveContentType(primaryExt);
                    origin = OriginOriginal;
                }

                if (!File.Exists(resolvedFilePath))
                {
                    return Validation("storage", "No se pudo resolver archivo para visualización");
                }

                var token = Guid.NewGuid().ToString("N");
                var expiresAt = DateTime.UtcNow.Add(DownloadTtl);

                _memoryCache.Set(BuildCacheKey(token), new VisualizacionFileCacheEntry(usuarioId, resolvedFilePath, resolvedContentType, Path.GetFileName(resolvedFilePath), expiresAt), new MemoryCacheEntryOptions
                {
                    AbsoluteExpiration = new DateTimeOffset(expiresAt)
                });

                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = true,
                    message = "OK",
                    data = new VisualizacionDocumentoResponseDto
                    {
                        IdDocumento = request.IdDocumento,
                        NombreGabinete = nombreGabinete,
                        FileName = Path.GetFileName(resolvedFilePath),
                        ContentType = resolvedContentType,
                        Origen = origin,
                        UrlTemporal = $"/api/gestor-documental/documentos/visualizacion/download/{token}",
                        ExpiresAt = expiresAt
                    },
                    meta = new AppMeta { Status = "success" },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "VisualizacionDocumento ResolveAsync failed");
                return Error("Error resolviendo documento", ex.Message);
            }
        }

        public bool TryResolveDownload(string token, int usuarioId, out string filePath, out string contentType, out string fileName)
        {
            try
            {
                filePath = string.Empty;
                contentType = string.Empty;
                fileName = string.Empty;

                if (string.IsNullOrWhiteSpace(token) || usuarioId <= 0)
                {
                    return false;
                }

                if (!_memoryCache.TryGetValue(BuildCacheKey(token), out VisualizacionFileCacheEntry? cacheEntry) || cacheEntry == null)
                {
                    return false;
                }

                if (cacheEntry.UsuarioId != usuarioId || cacheEntry.ExpiresAtUtc <= DateTime.UtcNow || !File.Exists(cacheEntry.FilePath))
                {
                    return false;
                }

                filePath = cacheEntry.FilePath;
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

        private static List<string> ResolveDocumentFiles(string folder, long idDocumento, int paginas)
        {
            var baseName = $"DIG{idDocumento:D8}";
            var candidates = Directory.GetFiles(folder, $"{baseName}.*", SearchOption.TopDirectoryOnly)
                .Where(f => !string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (candidates.Count == 0)
            {
                return [];
            }

            var tifPrimary = candidates
                .Where(IsTifFile)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();

            if (!string.IsNullOrWhiteSpace(tifPrimary))
            {
                var ordered = new List<string> { tifPrimary };

                var sidecars = candidates
                    .Where(f => !string.Equals(f, tifPrimary, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new { File = f, IsSidecar = TryGetLegacyTifSidecarIndex(baseName, f, out var idx), Index = idx })
                    .Where(x => x.IsSidecar)
                    .OrderBy(x => x.Index)
                    .ThenBy(x => x.File, StringComparer.OrdinalIgnoreCase)
                    .Select(x => x.File);

                ordered.AddRange(sidecars);

                if (ordered.Count == 1 && paginas > 1)
                {
                    ordered.AddRange(
                        candidates.Where(f => !string.Equals(f, tifPrimary, StringComparison.OrdinalIgnoreCase))
                                  .OrderBy(f => f, StringComparer.OrdinalIgnoreCase));
                }

                return ordered.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            }

            var primary = candidates
                .OrderByDescending(f => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .First();

            var files = new List<string> { primary };

            for (var i = 0; i < Math.Max(0, paginas - 1); i++)
            {
                var sidecar = Path.Combine(folder, $"{baseName}.{i:D4}");
                if (File.Exists(sidecar))
                {
                    files.Add(sidecar);
                }
            }

            if (files.Count == 1 && paginas > 1)
            {
                files.AddRange(candidates.Where(f => !string.Equals(f, primary, StringComparison.OrdinalIgnoreCase)));
            }

            return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static bool IsTifFile(string filePath)
        {
            var ext = Path.GetExtension(filePath);
            return string.Equals(ext, ".tif", StringComparison.OrdinalIgnoreCase)
                || string.Equals(ext, ".tiff", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsLegacyTifSidecarFile(string filePath)
        {
            var ext = Path.GetExtension(filePath);
            if (string.IsNullOrWhiteSpace(ext))
            {
                return false;
            }

            var numeric = ext.TrimStart('.');
            return numeric.Length > 0 && numeric.All(char.IsDigit);
        }

        private static bool TryGetLegacyTifSidecarIndex(string baseName, string filePath, out int index)
        {
            index = -1;
            try
            {
                var nameWithoutExt = Path.GetFileNameWithoutExtension(filePath);
                if (!string.Equals(nameWithoutExt, baseName, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }

                var ext = Path.GetExtension(filePath).TrimStart('.');
                if (string.IsNullOrWhiteSpace(ext) || !ext.All(char.IsDigit))
                {
                    return false;
                }

                return int.TryParse(ext, NumberStyles.None, CultureInfo.InvariantCulture, out index);
            }
            catch
            {
                index = -1;
                return false;
            }
        }

        private static string ResolveContentType(string extension)
        {
            return extension switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".tif" or ".tiff" => "image/tiff",
                _ => "application/octet-stream"
            };
        }

        private static string BuildCacheKey(string token)
        {
            return $"visualizacion:{token.Trim()}";
        }

        private static AppResponses<VisualizacionDocumentoResponseDto?> Validation(string field, string message)
        {
            try
            {
                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = false,
                    message = "Error de validacion",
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
            catch
            {
                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = false,
                    message = "Error de validacion",
                    data = null,
                    meta = new AppMeta { Status = "validation" },
                    errors = []
                };
            }
        }

        private static AppResponses<VisualizacionDocumentoResponseDto?> Error(string message, string details)
        {
            try
            {
                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = false,
                    message = message,
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "visualizacion",
                            Message = details
                        }
                    ]
                };
            }
            catch
            {
                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = false,
                    message = "Error",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors = []
                };
            }
        }

        private sealed record VisualizacionFileCacheEntry(int UsuarioId, string FilePath, string ContentType, string FileName, DateTime ExpiresAtUtc);
    }
}
