using System.Collections.Generic;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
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

            var trd = context.Command.Trd;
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
