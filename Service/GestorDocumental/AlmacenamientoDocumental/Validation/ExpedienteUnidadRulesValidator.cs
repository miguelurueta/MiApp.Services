using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Options;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class ExpedienteUnidadRulesValidator : BaseStorageValidator
    {
        private readonly IStorageOptionsResolver _optionsResolver;

        public ExpedienteUnidadRulesValidator(IStorageOptionsResolver optionsResolver)
        {
            _optionsResolver = optionsResolver;
        }

        public override int Order => 100;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context.Command == null)
            {
                return;
            }

            var options = context.ResolvedOptions ?? await _optionsResolver.ResolveAsync(context.NombreGabinete, context.DefaultDbAlias);
            context.ResolvedOptions = options;

            if (!options.AplicaUnidadConservacion)
            {
                return;
            }

            var expediente = context.Command.Expediente;
            if (expediente == null)
            {
                AddError(errors, "EXP_UNI_REQUIRED", "Expediente o unidad de conservacion requerida por configuracion del gabinete");
                return;
            }

            var tieneExpediente = expediente.IdExpediente.HasValue && expediente.IdExpediente.Value > 0;
            var tieneUnidad = expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value > 0;

            if (!tieneExpediente && !tieneUnidad)
            {
                AddError(errors, "EXP_UNI_REQUIRED", "Debe informar expediente o unidad de conservacion");
            }

            if (tieneExpediente && tieneUnidad)
            {
                AddError(errors, "EXP_UNI_AMBIGUO", "No se permite expediente y unidad de conservación simultáneamente");
            }

            if (expediente.IdExpediente.HasValue && expediente.IdExpediente.Value <= 0)
            {
                AddError(errors, "EXP_UNI_INVALID", "IdExpediente invalido");
            }

            if (expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value <= 0)
            {
                AddError(errors, "EXP_UNI_INVALID", "IdUnidadConservacion invalido");
            }

            if (tieneExpediente && (!expediente.IdClaseDocumento.HasValue || expediente.IdClaseDocumento.Value <= 0))
            {
                AddError(errors, "EXP_CLASE_REQUIRED", "IdClaseDocumento requerido cuando se informa IdExpediente");
            }

            if (tieneUnidad && (!expediente.IdClaseDocumento.HasValue || expediente.IdClaseDocumento.Value <= 0))
            {
                AddError(errors, "UNI_CLASE_REQUIRED", "IdClaseDocumento requerido cuando se informa IdUnidadConservacion");
            }
        }
    }
}
