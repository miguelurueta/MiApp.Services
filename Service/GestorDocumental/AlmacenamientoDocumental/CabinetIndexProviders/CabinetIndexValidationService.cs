using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Linq;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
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
