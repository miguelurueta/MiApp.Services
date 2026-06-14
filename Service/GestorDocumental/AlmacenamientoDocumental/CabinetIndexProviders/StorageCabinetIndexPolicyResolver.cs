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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class StorageCabinetIndexPolicyResolver : IStorageCabinetIndexPolicyResolver
    {
        private readonly IStorageCabinetIndexProviderPolicyCatalog _catalog;

        public StorageCabinetIndexPolicyResolver(IStorageCabinetIndexProviderPolicyCatalog catalog)
        {
            _catalog = catalog;
        }

        public StorageCabinetIndexProviderPolicy Resolve(StorageContext context)
        {
            var seed = context?.StorageCabinetIndexSeed ?? context?.Command?.StorageCabinetIndexSeed;
            if (seed == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.PolicyNotFound, "StorageCabinetIndexSeed requerido para resolver policy");
            }

            var providerKey = seed.ProviderKey?.Trim();
            if (string.IsNullOrWhiteSpace(providerKey))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedProviderRequired, "ProviderKey requerido para resolver policy");
            }

            return _catalog.Resolve(providerKey, seed.Version);
        }
    }
}
