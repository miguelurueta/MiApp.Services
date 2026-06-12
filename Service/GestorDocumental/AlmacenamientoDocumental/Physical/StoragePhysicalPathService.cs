using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.IO;
using Microsoft.Extensions.Logging;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StoragePhysicalPathService : IStoragePhysicalPathService
    {
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IStoragePathResolver _pathResolver;
        private readonly ILogger<StoragePhysicalPathService> _logger;

        public StoragePhysicalPathService(
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IStoragePathResolver pathResolver,
            ILogger<StoragePhysicalPathService> logger)
        {
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _pathResolver = pathResolver;
            _logger = logger;
        }

        public async Task<StoragePhysicalPathModel> ResolveAsync(StorageContext context, StorageIdentityModel identity)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (identity == null)
            {
                throw new ArgumentNullException(nameof(identity));
            }

            var nombreGabinete = context.Command?.NombreGabinete;
            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                nombreGabinete = context.NombreGabinete;
            }

            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                throw new StoragePhysicalException("NombreGabinete requerido");
            }

            var route = await _routeRepository.GetRouteAsync(nombreGabinete.Trim(), context.DefaultDbAlias);
            if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
            {
                throw new StoragePhysicalException("No se encontró ruta de almacenamiento para gabinete");
            }

            var folder = _folderPolicy.ResolveFolder(
                route.RutaAlmacenamiento,
                nombreGabinete,
                identity.Disco,
                identity.Carpeta);

            var relativeFinalPath = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
            var safeFinalPath = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFinalPath);

            _logger.LogInformation(
                "ruta fisica legacy resuelta requestId={RequestId} gabinete={Gabinete} disco={Disco} carpeta={Carpeta}",
                context.RequestId,
                nombreGabinete,
                identity.Disco,
                identity.Carpeta);

            return new StoragePhysicalPathModel
            {
                StorageRoot = Path.GetFullPath(route.RutaAlmacenamiento.Trim().Replace('/', Path.DirectorySeparatorChar)),
                NombreGabinete = nombreGabinete.Trim(),
                Disco = identity.Disco,
                Carpeta = identity.Carpeta,
                RutaGabineteDisco = folder.RutaGabineteDisco,
                CarpetaLegacy = folder.CarpetaLegacy,
                RutaFinal = safeFinalPath
            };
        }
    }
}
