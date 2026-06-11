using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class CabinetIndexFieldOwnershipPolicy : ICabinetIndexFieldOwnershipPolicy
    {
        public CabinetIndexFieldOwnershipStrategy Resolve(string logicalName, StorageCabinetIndexProviderPolicy? policy)
        {
            if (!string.IsNullOrWhiteSpace(logicalName)
                && policy?.FieldOwnership.TryGetValue(logicalName.Trim(), out var strategy) == true)
            {
                return strategy;
            }

            return CabinetIndexFieldOwnershipStrategy.WarnAndKeepRequest;
        }
    }
}
