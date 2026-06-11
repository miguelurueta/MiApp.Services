using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface IStorageCabinetIndexProviderResolver
    {
        IStorageCabinetIndexProvider Resolve(StorageCabinetIndexProviderPolicy policy);
    }
}
