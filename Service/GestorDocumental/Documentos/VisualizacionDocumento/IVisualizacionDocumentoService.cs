using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.VisualizacionDocumento;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.Documentos.PdfTools;
using System.Diagnostics;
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
            var stopwatch = Stopwatch.StartNew();
            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido", "Resolve visualizacion fallo: request null");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaulalias", "Claim invalido: defaulalias", "Resolve visualizacion fallo: claim defaulalias vacio");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioid", "Claim invalido: usuarioid", "Resolve visualizacion fallo: claim usuarioid invalido");
                }

                if (string.IsNullOrWhiteSpace(request.NombreGabinete))
                {
                    return Validation("NombreGabinete", "NombreGabinete requerido", "Resolve visualizacion fallo: NombreGabinete requerido");
                }

                if (request.IdDocumento <= 0)
                {
                    return Validation("IdDocumento", "IdDocumento inválido", "Resolve visualizacion fallo: IdDocumento invalido");
                }

                var nombreGabinete = request.NombreGabinete.Trim();
                var alias = defaultDbAlias.Trim();

                _logger.LogInformation(
                    "Visualizacion documento resolve iniciado idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias}",
                    request.IdDocumento,
                    nombreGabinete,
                    usuarioId,
                    alias);

                var location = await _locationRepository.GetLocationByIdAsync(nombreGabinete, request.IdDocumento, alias);
                if (location == null)
                {
                    return Validation(
                        "IdDocumento",
                        "No existe documento en gabinete",
                        $"Resolve visualizacion fallo: metadata no encontrada | idDocumento={request.IdDocumento} | gabinete={nombreGabinete}");
                }

                var metadataValidation = ValidateLocation(location.Disco, location.Carpeta, location.Paginas, request.IdDocumento, nombreGabinete);
                if (metadataValidation != null)
                {
                    return metadataValidation;
                }

                var routes = await _routeRepository.GetRoutesAsync(nombreGabinete, alias);
                var routeResolution = ResolveDocumentFilesFromRoutes(
                    routes,
                    nombreGabinete,
                    request.IdDocumento,
                    location.Disco,
                    location.Carpeta,
                    location.Paginas,
                    usuarioId,
                    alias);

                if (!routeResolution.Success)
                {
                    return Validation(
                        "storage",
                        routeResolution.UserMessage,
                        $"Resolve visualizacion fallo: {routeResolution.TechnicalReason} | idDocumento={request.IdDocumento} | gabinete={nombreGabinete} | rutasEvaluadas={routeResolution.EvaluatedRoutes}");
                }

                var primaryFile = routeResolution.Files[0];
                var primaryExt = Path.GetExtension(primaryFile).ToLowerInvariant();
                var isTifFlow = primaryExt is ".tif" or ".tiff" || routeResolution.Files.Any(IsLegacyTifSidecarFile);

                string resolvedFilePath;
                string resolvedContentType;
                string origin;

                if (isTifFlow)
                {
                    resolvedFilePath = await _tifToPdfConverter.BuildTemporaryPdfFromTiffAsync(nombreGabinete, request.IdDocumento, routeResolution.Files);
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
                    return Validation(
                        "storage",
                        "No se pudo resolver archivo para visualización",
                        $"Resolve visualizacion fallo: archivo final no existe | idDocumento={request.IdDocumento} | gabinete={nombreGabinete} | rutasEvaluadas={routeResolution.EvaluatedRoutes}");
                }

                var token = Guid.NewGuid().ToString("N");
                var expiresAt = DateTime.UtcNow.Add(DownloadTtl);

                _memoryCache.Set(BuildCacheKey(token), new VisualizacionFileCacheEntry(usuarioId, resolvedFilePath, resolvedContentType, Path.GetFileName(resolvedFilePath), expiresAt), new MemoryCacheEntryOptions
                {
                    AbsoluteExpiration = new DateTimeOffset(expiresAt)
                });

                _logger.LogInformation(
                    "Visualizacion documento resolve exitoso idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} rutasEvaluadas={RutasEvaluadas} rutaGanadoraIndex={RutaGanadoraIndex} modo={Modo} extension={Extension} durationMs={DurationMs}",
                    request.IdDocumento,
                    nombreGabinete,
                    usuarioId,
                    routeResolution.EvaluatedRoutes,
                    routeResolution.WinningRouteIndex,
                    origin,
                    primaryExt,
                    stopwatch.ElapsedMilliseconds);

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
                _logger.LogError(
                    ex,
                    "VisualizacionDocumento ResolveAsync failed idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} durationMs={DurationMs}",
                    request?.IdDocumento,
                    request?.NombreGabinete,
                    usuarioId,
                    stopwatch.ElapsedMilliseconds);
                return Error("Error resolviendo documento", "No fue posible resolver el documento para visualización");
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

        private AppResponses<VisualizacionDocumentoResponseDto?>? ValidateLocation(int disco, int carpeta, int paginas, long idDocumento, string nombreGabinete)
        {
            if (disco <= 0)
            {
                _logger.LogWarning(
                    "Metadata invalida para visualizacion idDocumento={IdDocumento} gabinete={Gabinete} field=DISC value={Value}",
                    idDocumento,
                    nombreGabinete,
                    disco);
                return Validation(
                    "DISC",
                    "Metadata incompleta del documento",
                    $"Resolve visualizacion fallo: DISC invalido | idDocumento={idDocumento} | gabinete={nombreGabinete}");
            }

            if (carpeta <= 0)
            {
                _logger.LogWarning(
                    "Metadata invalida para visualizacion idDocumento={IdDocumento} gabinete={Gabinete} field=IDEX value={Value}",
                    idDocumento,
                    nombreGabinete,
                    carpeta);
                return Validation(
                    "IDEX",
                    "Metadata incompleta del documento",
                    $"Resolve visualizacion fallo: IDEX invalido | idDocumento={idDocumento} | gabinete={nombreGabinete}");
            }

            if (paginas < 0)
            {
                _logger.LogWarning(
                    "Metadata invalida para visualizacion idDocumento={IdDocumento} gabinete={Gabinete} field=PAG value={Value}",
                    idDocumento,
                    nombreGabinete,
                    paginas);
                return Validation(
                    "PAG",
                    "Metadata incompleta del documento",
                    $"Resolve visualizacion fallo: PAG invalido | idDocumento={idDocumento} | gabinete={nombreGabinete}");
            }

            return null;
        }

        private RouteResolutionResult ResolveDocumentFilesFromRoutes(
            IReadOnlyList<StorageRouteModel>? routes,
            string nombreGabinete,
            long idDocumento,
            int disco,
            int carpeta,
            int paginas,
            int usuarioId,
            string defaultDbAlias)
        {
            if (routes == null || routes.Count == 0)
            {
                return RouteResolutionResult.Fail("No existe ruta de almacenamiento para el gabinete", "sin rutas activas", 0);
            }

            var evaluatedRoutes = 0;
            var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var routeIndex = 0;
            var lastReason = "documento fisico no encontrado";

            foreach (var route in routes)
            {
                routeIndex++;

                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    lastReason = "ruta_gabi vacia";
                    _logger.LogWarning(
                        "Ruta storage invalida para visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route?.OrdenRuta,
                        route?.IdRuta,
                        lastReason);
                    continue;
                }

                if (route.OrdenRuta == null || route.IdRuta == null)
                {
                    lastReason = "metadata de ruta incompleta";
                    _logger.LogWarning(
                        "Ruta storage con metadata incompleta idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta,
                        lastReason);
                    continue;
                }

                string storageRoot;
                try
                {
                    storageRoot = Path.GetFullPath(route.RutaAlmacenamiento.Trim().Replace('/', Path.DirectorySeparatorChar));
                }
                catch (Exception ex)
                {
                    lastReason = "ruta_gabi invalida";
                    _logger.LogError(
                        ex,
                        "Ruta storage invalida para visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta,
                        lastReason);
                    continue;
                }

                var normalizedRoot = storageRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!seenRoots.Add(normalizedRoot))
                {
                    _logger.LogWarning(
                        "Ruta storage duplicada omitida idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta);
                    continue;
                }

                evaluatedRoutes++;

                try
                {
                    _logger.LogInformation(
                        "Evaluando ruta storage visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta);

                    var folder = _folderPolicy.ResolveFolder(route.RutaAlmacenamiento, nombreGabinete, disco, carpeta);
                    var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                    var finalFolder = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);
                    if (!Directory.Exists(finalFolder))
                    {
                        lastReason = "carpeta fisica no encontrada";
                        _logger.LogWarning(
                            "Ruta storage sin carpeta visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                            idDocumento,
                            nombreGabinete,
                            usuarioId,
                            defaultDbAlias,
                            routeIndex,
                            route.OrdenRuta,
                            route.IdRuta,
                            lastReason);
                        continue;
                    }

                    var files = ResolveDocumentFiles(finalFolder, idDocumento, paginas);
                    if (files.Count == 0)
                    {
                        lastReason = "archivo fisico no encontrado";
                        _logger.LogWarning(
                            "Ruta storage sin archivo visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                            idDocumento,
                            nombreGabinete,
                            usuarioId,
                            defaultDbAlias,
                            routeIndex,
                            route.OrdenRuta,
                            route.IdRuta,
                            lastReason);
                        continue;
                    }

                    _logger.LogInformation(
                        "Ruta storage ganadora visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} archivos={Archivos}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta,
                        files.Count);

                    return RouteResolutionResult.Ok(files, evaluatedRoutes, routeIndex);
                }
                catch (Exception ex)
                {
                    lastReason = "fallo resolucion fisica";
                    _logger.LogError(
                        ex,
                        "Fallo evaluando ruta storage visualizacion idDocumento={IdDocumento} gabinete={Gabinete} usuarioId={UsuarioId} defaultDbAlias={DefaultDbAlias} rutaIntentoIndex={RutaIntentoIndex} ordenRuta={OrdenRuta} idRuta={IdRuta} failReason={FailReason}",
                        idDocumento,
                        nombreGabinete,
                        usuarioId,
                        defaultDbAlias,
                        routeIndex,
                        route.OrdenRuta,
                        route.IdRuta,
                        lastReason);
                }
            }

            var technicalReason = evaluatedRoutes == 0
                ? $"sin rutas evaluables: {lastReason}"
                : lastReason;

            return RouteResolutionResult.Fail("No se encontró documento físico para visualización", technicalReason, evaluatedRoutes);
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

        private static AppResponses<VisualizacionDocumentoResponseDto?> Validation(string field, string userMessage, string? technicalMessage = null)
        {
            try
            {
                return new AppResponses<VisualizacionDocumentoResponseDto?>
                {
                    success = false,
                    message = string.IsNullOrWhiteSpace(technicalMessage) ? "Error de validacion" : technicalMessage,
                    data = null,
                    meta = new AppMeta { Status = "validation" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Field = field,
                            Message = userMessage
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

        private static AppResponses<VisualizacionDocumentoResponseDto?> Error(string message, string userMessage)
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
                            Message = userMessage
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

        private sealed record RouteResolutionResult(
            bool Success,
            List<string> Files,
            int EvaluatedRoutes,
            int? WinningRouteIndex,
            string UserMessage,
            string TechnicalReason)
        {
            public static RouteResolutionResult Ok(List<string> files, int evaluatedRoutes, int winningRouteIndex)
            {
                return new RouteResolutionResult(true, files, evaluatedRoutes, winningRouteIndex, string.Empty, string.Empty);
            }

            public static RouteResolutionResult Fail(string userMessage, string technicalReason, int evaluatedRoutes)
            {
                return new RouteResolutionResult(false, [], evaluatedRoutes, null, userMessage, technicalReason);
            }
        }
    }
}
