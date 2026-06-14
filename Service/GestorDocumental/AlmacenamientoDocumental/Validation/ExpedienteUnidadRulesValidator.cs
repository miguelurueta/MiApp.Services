using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Collections.Generic;
using System.Threading.Tasks;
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

            var expediente = context.Command.StorageExpediente;
            if (expediente == null)
            {
                return;
            }

            var tieneExpediente = expediente.IdExpediente.HasValue && expediente.IdExpediente.Value > 0;
            var tieneUnidad = expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value > 0;

            if (expediente.IdExpediente.HasValue && expediente.IdExpediente.Value <= 0)
            {
                AddError(errors, "EXP_UNI_INVALID", "IdExpediente invalido");
            }

            if (expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value <= 0)
            {
                AddError(errors, "EXP_UNI_INVALID", "IdUnidadConservacion invalido");
            }

            if (expediente.IdTipoUnidadDocumental.HasValue && expediente.IdTipoUnidadDocumental.Value <= 0)
            {
                AddError(errors, "EXP_UNI_INVALID", "IdTipoUnidadDocumental invalido");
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
