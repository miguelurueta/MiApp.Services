using System.Linq;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public sealed class CabinetIndexValidationService : ICabinetIndexValidationService
    {
        public void Validate(StorageContext context, StorageCabinetIndexResolution resolution)
        {
            if (context == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "StorageContext requerido");
            }

            if (resolution == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "CabinetIndexResolution requerida");
            }

            if (string.IsNullOrWhiteSpace(resolution.ProviderName)
                || string.IsNullOrWhiteSpace(resolution.ProviderVersion)
                || string.IsNullOrWhiteSpace(resolution.CabinetName)
                || string.IsNullOrWhiteSpace(resolution.SourceModule))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "CabinetIndexResolution incompleta");
            }

            if (resolution.Fields == null || resolution.Fields.Count == 0)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "CabinetIndexResolution.Fields requerido");
            }

            if (resolution.Fields.Any(field => string.IsNullOrWhiteSpace(field.LogicalName)))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "CabinetIndexResolution contiene campo sin nombre logico");
            }
        }
    }
}
