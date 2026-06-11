using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface ICabinetIndexProviderExecutionContextBuilder
    {
        CabinetIndexProviderExecutionContext Build(StorageContext context, StorageCabinetIndexProviderPolicy? policy = null);
    }
}
