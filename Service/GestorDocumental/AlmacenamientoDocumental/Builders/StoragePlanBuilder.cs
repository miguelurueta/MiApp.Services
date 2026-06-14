using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.IO;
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
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public sealed class StoragePlanBuilder : IStoragePlanBuilder
    {
        private readonly IStoragePathResolver _pathResolver;
        private readonly IStoragePhysicalPathService _physicalPathService;
        private readonly IStorageExtensionResolver _extensionResolver;
        private readonly IStorageNamingService _namingService;

        public StoragePlanBuilder(
            IStoragePathResolver pathResolver,
            IStoragePhysicalPathService physicalPathService,
            IStorageExtensionResolver extensionResolver,
            IStorageNamingService namingService)
        {
            _pathResolver = pathResolver;
            _physicalPathService = physicalPathService;
            _extensionResolver = extensionResolver;
            _namingService = namingService;
        }

        public async Task<StorageFilePlanModel> BuildFilePlanAsync(StorageContext context, StorageTransactionResult transactionResult)
        {
            if (context == null)
            {
                throw new StoragePhysicalException("StorageContext requerido");
            }

            if (transactionResult == null)
            {
                throw new StoragePhysicalException("StorageTransactionResult requerido");
            }

            var identity = transactionResult.IdentityReservation?.Identity;
            if (identity == null || identity.IdAlmacen <= 0)
            {
                throw new StoragePhysicalException("Identidad de almacenamiento inválida para plan físico");
            }

            var command = context.Command ?? throw new StoragePhysicalException("Command requerido para plan físico");
            if (command.StorageDocumentos == null || command.StorageDocumentos.Count == 0)
            {
                throw new StoragePhysicalException("No hay documentos para plan físico");
            }

            var technicalClassification = context.ExtensionClassification;
            if (technicalClassification == null)
            {
                var extensionFallback = command.StorageDocumentos.FirstOrDefault()?.Extension;
                if (string.IsNullOrWhiteSpace(extensionFallback))
                {
                    extensionFallback = context.PhysicalMetadata?.Formato;
                }

                technicalClassification = await _extensionResolver.ResolveByExtensionAsync(
                    extensionFallback ?? string.Empty,
                    context.DefaultDbAlias);
                context.ExtensionClassification = technicalClassification;
            }

            var naming = _namingService.Generate(identity.IdAlmacen, technicalClassification.ExtensionNormalizada);

            var physicalPath = await _physicalPathService.ResolveAsync(context, identity);

            var archivosOrigen = command.StorageDocumentos
                .Select(d => _pathResolver.GetTemporaryFilePath(context.RutaTemporalId, d.ArchivoTemporalId))
                .ToList();

            return new StorageFilePlanModel
            {
                StorageRoot = physicalPath.StorageRoot,
                RutaFinal = physicalPath.RutaFinal,
                NombreArchivoPrincipal = naming.NombreArchivoPrincipal,
                NombreXml = naming.NombreXml,
                SegundoNombreDocumental = naming.SegundoNombre,
                ArchivosOrigen = archivosOrigen
            };
        }
    }
}
