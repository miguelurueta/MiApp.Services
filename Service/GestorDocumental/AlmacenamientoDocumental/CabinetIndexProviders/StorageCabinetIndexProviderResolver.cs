using System;
using System.Collections.Generic;
using System.Linq;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class StorageCabinetIndexProviderResolver : IStorageCabinetIndexProviderResolver
    {
        private readonly IReadOnlyList<IStorageCabinetIndexProvider> _providers;

        public StorageCabinetIndexProviderResolver(IEnumerable<IStorageCabinetIndexProvider> providers)
        {
            _providers = providers.ToList();
        }

        public IStorageCabinetIndexProvider Resolve(StorageCabinetIndexProviderPolicy policy)
        {
            if (policy == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.PolicyNotFound, "Policy requerida");
            }

            var matches = _providers
                .Where(provider =>
                    string.Equals(provider.SupportedProviderKey, policy.ProviderKey, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(provider.ProviderName, policy.ProviderName, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count == 0)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.ProviderNotFound,
                    $"Provider no registrado para ProviderKey={policy.ProviderKey}");
            }

            if (matches.Count > 1)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.ProviderDuplicated,
                    $"Provider duplicado para ProviderKey={policy.ProviderKey}");
            }

            return matches[0];
        }
    }
}
