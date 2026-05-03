using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public sealed class StorageXmlBuilder : IStorageXmlBuilder
    {
        public StorageXmlModel BuildXmlModel(StorageContext context, StorageTransactionResult transactionResult)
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
                throw new StoragePhysicalException("Identidad de almacenamiento inválida para XML");
            }

            var metadata = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["RequestId"] = context.RequestId,
                ["NombreGabinete"] = context.NombreGabinete,
                ["RutaTemporalId"] = context.RutaTemporalId,
                ["NombreDocumento"] = context.NombreDocumento,
                ["IdRegistroProduccionDocumental"] = transactionResult.IdRegistroProduccionDocumental?.ToString(),
                ["Radicado"] = context.Command?.Inventario?.Radicado
            };

            if (context.Command?.CamposIndexacion != null)
            {
                foreach (var campo in context.Command.CamposIndexacion)
                {
                    var key = $"Campo_{campo.NombreCampo?.Trim()}";
                    if (string.IsNullOrWhiteSpace(key) || metadata.ContainsKey(key))
                    {
                        continue;
                    }

                    metadata[key] = campo.Valor?.Trim();
                }
            }

            return new StorageXmlModel
            {
                IdAlmacen = identity.IdAlmacen,
                Disco = identity.Disco,
                Carpeta = identity.Carpeta,
                Paginas = identity.NumeroPaginasCarpeta,
                Usuario = context.Usuario,
                Metadata = metadata
            };
        }
    }
}
