using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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
            var seed = context?.CabinetIndexSeed ?? context?.Command?.CabinetIndexSeed;
            if (seed == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.PolicyNotFound, "CabinetIndexSeed requerido para resolver policy");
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
