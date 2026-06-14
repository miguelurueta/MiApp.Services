using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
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
                ["Radicado"] = context.Command?.StorageInventario?.Radicado,
                ["Formato"] = context.PhysicalMetadata?.Formato,
                ["Tamano"] = context.PhysicalMetadata?.TamanoLegacy,
                ["NumeroPaginasDocumento"] = context.PhysicalMetadata?.NumeroPaginas.ToString()
            };

            var camposIndexacion = context.StorageEffectiveCamposIndexacion.Count > 0
                ? context.StorageEffectiveCamposIndexacion
                : context.Command?.StorageCamposIndexacion;

            if (camposIndexacion != null)
            {
                foreach (var campo in camposIndexacion)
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
