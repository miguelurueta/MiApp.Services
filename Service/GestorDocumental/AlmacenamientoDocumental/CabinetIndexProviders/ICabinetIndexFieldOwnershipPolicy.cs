using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface ICabinetIndexFieldOwnershipPolicy
    {
        CabinetIndexFieldOwnershipStrategy Resolve(string logicalName, StorageCabinetIndexProviderPolicy? policy);
    }
}
