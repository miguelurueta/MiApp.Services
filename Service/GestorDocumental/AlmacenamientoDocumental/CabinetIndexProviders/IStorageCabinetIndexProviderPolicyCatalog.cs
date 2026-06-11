using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface IStorageCabinetIndexProviderPolicyCatalog
    {
        StorageCabinetIndexProviderPolicy Resolve(string providerKey, string? version);
    }
}
