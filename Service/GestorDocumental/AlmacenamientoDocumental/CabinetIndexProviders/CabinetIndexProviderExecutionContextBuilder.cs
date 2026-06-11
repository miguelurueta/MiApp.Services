using System;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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
            var seed = context.CabinetIndexSeed ?? command.CabinetIndexSeed;

            return new CabinetIndexProviderExecutionContext
            {
                RequestId = context.RequestId,
                CommonContext = new CabinetIndexCommonContext
                {
                    NombreGabinete = context.NombreGabinete,
                    RequestId = context.RequestId,
                    CamposIndexacion = command.CamposIndexacion ?? [],
                    Inventario = command.Inventario,
                    Trd = command.Trd,
                    Expediente = command.Expediente,
                    Workflow = command.Workflow,
                    AnexoRespuesta = command.AnexoRespuesta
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
