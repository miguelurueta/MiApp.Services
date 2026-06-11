using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface ICabinetIndexEffectiveFieldsService
    {
        CabinetIndexEffectiveFieldsResult Build(
            StorageContext context,
            StorageCabinetIndexResolution? resolution,
            StorageCabinetIndexProviderPolicy? policy);
    }
}
