using System.IO;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public sealed class StoragePlanBuilder : IStoragePlanBuilder
    {
        private readonly IStoragePathResolver _pathResolver;

        public StoragePlanBuilder(IStoragePathResolver pathResolver)
        {
            _pathResolver = pathResolver;
        }

        public StorageFilePlanModel BuildFilePlan(StorageContext context, StorageTransactionResult transactionResult)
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
            if (command.Documentos == null || command.Documentos.Count == 0)
            {
                throw new StoragePhysicalException("No hay documentos para plan físico");
            }

            var storageRoot = _pathResolver.GetStorageRoot(context.NombreGabinete);
            var rutaFinal = _pathResolver.GetFinalFolder(
                context.NombreGabinete,
                identity.Disco,
                identity.Carpeta);

            var archivosOrigen = command.Documentos
                .Select(d => _pathResolver.GetTemporaryFilePath(context.RutaTemporalId, d.ArchivoTemporalId))
                .ToList();

            return new StorageFilePlanModel
            {
                StorageRoot = storageRoot,
                RutaFinal = rutaFinal,
                NombreArchivoPrincipal = BuildMainFileName(command.NombreDocumento, identity.IdAlmacen),
                ArchivosOrigen = archivosOrigen
            };
        }

        private static string BuildMainFileName(string nombreDocumento, long idAlmacen)
        {
            var extension = Path.GetExtension(nombreDocumento);
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".bin";
            }

            return $"alm_{idAlmacen}{extension.ToLowerInvariant()}";
        }
    }
}
