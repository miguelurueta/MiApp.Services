using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class GabineteRequiredFieldsValidator : BaseStorageValidator
    {
        private readonly IStorageGabineteMetadataProvider _metadataProvider;
        private readonly IStorageRequiredFieldsValidator _requiredFieldsValidator;
        private readonly ILogger<GabineteRequiredFieldsValidator> _logger;

        public GabineteRequiredFieldsValidator(
            IStorageGabineteMetadataProvider metadataProvider,
            IStorageRequiredFieldsValidator requiredFieldsValidator,
            ILogger<GabineteRequiredFieldsValidator> logger)
        {
            _metadataProvider = metadataProvider;
            _requiredFieldsValidator = requiredFieldsValidator;
            _logger = logger;
        }

        public override int Order => 70;

        public override async Task ValidateAsync(StorageContext context, List<StorageError> errors)
        {
            if (context.Command == null)
            {
                return;
            }

            try
            {
                var metadataResult = await _metadataProvider.GetMetadataAsync(
                    context.Command.NombreGabinete,
                    context.DefaultDbAlias);

                context.GabineteFieldsMetadata = metadataResult.Campos;

                var camposEntrada = (context.EffectiveCamposIndexacion.Count > 0
                        ? context.EffectiveCamposIndexacion
                        : context.Command.CamposIndexacion ?? Array.Empty<MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.CampoIndexacionDto>())
                    .ToList();

                _requiredFieldsValidator.Validate(
                    metadataResult.Campos,
                    camposEntrada,
                    context.Command.EvaluarCamposObligatorios);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Validacion de metadata/campos fallida requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.Command.NombreGabinete);

                AddError(errors, ResolveCode(ex.Message), ex.Message);
            }
        }

        private static string ResolveCode(string message)
        {
            if (message.Contains("No existe metadata", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("Metadata nula", StringComparison.OrdinalIgnoreCase))
            {
                return "GAB_FIELDS_NOT_FOUND";
            }

            if (message.Contains("Cantidad de campos", StringComparison.OrdinalIgnoreCase))
            {
                return "GAB_FIELDS_MISMATCH";
            }

            if (message.Contains("Desalineación campo", StringComparison.OrdinalIgnoreCase))
            {
                return "GAB_FIELD_UNKNOWN";
            }

            if (message.Contains("Campo obligatorio vacío", StringComparison.OrdinalIgnoreCase))
            {
                return "GAB_REQUIRED_EMPTY";
            }

            return "GABINETE_METADATA";
        }
    }
}
