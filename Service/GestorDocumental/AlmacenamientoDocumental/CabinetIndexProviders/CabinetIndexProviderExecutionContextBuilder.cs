using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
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
    public sealed class CabinetIndexProviderExecutionContextBuilder : ICabinetIndexProviderExecutionContextBuilder
    {
        public CabinetIndexProviderExecutionContext Build(StorageContext context, StorageCabinetIndexProviderPolicy? policy = null)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            var command = context.Command
                ?? throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "StorageContext.Command requerido");
            var seed = context.StorageCabinetIndexSeed ?? command.StorageCabinetIndexSeed;

            return new CabinetIndexProviderExecutionContext
            {
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                CommonContext = new CabinetIndexCommonContext
                {
                    NombreGabinete = context.NombreGabinete,
                    RequestId = context.RequestId,
                    StorageCamposIndexacion = command.StorageCamposIndexacion ?? [],
                    StorageInventario = command.StorageInventario,
                    StorageTrd = command.StorageTrd,
                    StorageExpediente = command.StorageExpediente,
                    StorageWorkflow = command.StorageWorkflow,
                    StorageAnexoRespuesta = command.StorageAnexoRespuesta
                },
                SpecializedPayload = seed?.Payload,
                Policy = policy,
                SourceModule = seed?.SourceModule,
                ProviderKey = seed?.ProviderKey,
                PayloadVersion = seed?.Version
            };
        }
    }
}
