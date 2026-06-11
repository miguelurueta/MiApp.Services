using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class StorageCabinetIndexProviderPolicyCatalog : IStorageCabinetIndexProviderPolicyCatalog
    {
        private readonly CabinetIndexProviderCatalogOptions _options;

        public StorageCabinetIndexProviderPolicyCatalog(IOptions<CabinetIndexProviderCatalogOptions>? options = null)
        {
            _options = options?.Value ?? new CabinetIndexProviderCatalogOptions();
        }

        public StorageCabinetIndexProviderPolicy Resolve(string providerKey, string? version)
        {
            if (string.IsNullOrWhiteSpace(providerKey))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedProviderRequired, "ProviderKey requerido para resolver policy");
            }

            var normalizedVersion = string.IsNullOrWhiteSpace(version) ? "1.0.0" : version.Trim();
            var matches = _options.Providers
                .Where(provider =>
                    string.Equals(provider.ProviderKey?.Trim(), providerKey.Trim(), StringComparison.OrdinalIgnoreCase)
                    && string.Equals(provider.ProviderVersion?.Trim() ?? "1.0.0", normalizedVersion, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (matches.Count == 0)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.PolicyNotFound,
                    $"Policy no registrada para ProviderKey={providerKey} Version={normalizedVersion}");
            }

            if (matches.Count > 1)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.PolicyAmbiguous,
                    $"Policy duplicada para ProviderKey={providerKey} Version={normalizedVersion}");
            }

            var match = matches[0];
            return new StorageCabinetIndexProviderPolicy
            {
                ProviderKey = match.ProviderKey?.Trim() ?? providerKey.Trim(),
                ProviderName = string.IsNullOrWhiteSpace(match.ProviderName)
                    ? providerKey.Trim()
                    : match.ProviderName.Trim(),
                ProviderVersion = normalizedVersion,
                SourceModule = match.SourceModule,
                PayloadDescriptor = new CabinetIndexSpecializedPayloadDescriptor
                {
                    ProviderKey = match.ProviderKey?.Trim() ?? providerKey.Trim(),
                    Version = normalizedVersion,
                    AllowedProperties = match.AllowedProperties,
                    ForbiddenCommonProperties = match.ForbiddenCommonProperties,
                    AllowNullPayload = match.AllowNullPayload
                },
                FieldOwnership = BuildFieldOwnership(match.FieldOwnership)
            };
        }

        private static IReadOnlyDictionary<string, CabinetIndexFieldOwnershipStrategy> BuildFieldOwnership(
            IReadOnlyDictionary<string, string> configured)
        {
            var result = new Dictionary<string, CabinetIndexFieldOwnershipStrategy>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in configured)
            {
                if (string.IsNullOrWhiteSpace(pair.Key))
                {
                    continue;
                }

                if (!Enum.TryParse<CabinetIndexFieldOwnershipStrategy>(pair.Value, ignoreCase: true, out var strategy))
                {
                    throw CabinetIndexStorageValidation.Exception(
                        CabinetIndexErrorCatalog.ParametersInvalid,
                        $"Estrategia FieldOwnership invalida para {pair.Key}: {pair.Value}");
                }

                result[pair.Key.Trim()] = strategy;
            }

            return result;
        }
    }
}
