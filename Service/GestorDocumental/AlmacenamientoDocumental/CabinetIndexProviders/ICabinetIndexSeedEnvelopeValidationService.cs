using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface ICabinetIndexSeedEnvelopeValidationService
    {
        void Validate(StorageContext context, StorageCabinetIndexProviderPolicy? policy = null);
    }
}
