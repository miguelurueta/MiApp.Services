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
    public sealed class TrdRulesValidator : BaseStorageValidator
    {
        private readonly IStorageOptionsResolver _optionsResolver;

        public TrdRulesValidator(IStorageOptionsResolver optionsResolver)
        {
            _optionsResolver = optionsResolver;
        }

        public override int Order => 90;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context.Command == null)
            {
                return;
            }

            var options = context.ResolvedOptions ?? await _optionsResolver.ResolveAsync(context.NombreGabinete, context.DefaultDbAlias);
            context.ResolvedOptions = options;

            if (!options.AplicaTrd)
            {
                return;
            }

            var trd = context.Command.StorageTrd;
            if (trd == null)
            {
                return;
            }

            if (trd?.IdArea < 0)
            {
                AddError(errors, "TRD_INVALID_AREA", "IdArea TRD invalido");
            }

            if (trd?.IdSerie < 0)
            {
                AddError(errors, "TRD_INVALID_SERIE", "IdSerie TRD invalido");
            }

            if (trd?.IdSubSerie < 0)
            {
                AddError(errors, "TRD_INVALID_SUBSERIE", "IdSubSerie TRD invalido");
            }

            if (trd?.IdTipoDocumento < 0)
            {
                AddError(errors, "TRD_INVALID_TIPO_DOCUMENTO", "IdTipoDocumento TRD invalido");
            }
        }
    }
}
