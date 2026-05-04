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
        private readonly ILogger<GabineteRequiredFieldsValidator> _logger;

        public GabineteRequiredFieldsValidator(
            IStorageGabineteMetadataProvider metadataProvider,
            ILogger<GabineteRequiredFieldsValidator> logger)
        {
            _metadataProvider = metadataProvider;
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
                var metadata = await _metadataProvider.GetFieldsAsync(context.NombreGabinete, context.DefaultDbAlias);
                context.GabineteFieldsMetadata = metadata;

                if (metadata == null || metadata.Count == 0)
                {
                    AddError(errors, "GAB_FIELDS_NOT_FOUND", "No se encontro metadata de campos para el gabinete");
                    return;
                }

                var requestFields = (context.EffectiveCamposIndexacion.Count > 0
                        ? context.EffectiveCamposIndexacion
                        : context.Command.CamposIndexacion ?? Array.Empty<MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.CampoIndexacionDto>())
                    .ToList();

                if (metadata.Count != requestFields.Count)
                {
                    _logger.LogWarning(
                        "Mismatch metadata/datos requestId={RequestId} cantidadCamposRequest={CamposRequest} cantidadCamposMetadata={CamposMetadata}",
                        context.RequestId,
                        requestFields.Count,
                        metadata.Count);
                    AddError(errors, "GAB_FIELDS_MISMATCH", "Cantidad de campos no coincide con metadata del gabinete");
                }

                var metadataNames = metadata
                    .Select(m => m.FieldName)
                    .Where(n => !string.IsNullOrWhiteSpace(n))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                foreach (var requestField in requestFields)
                {
                    if (!metadataNames.Contains(requestField.NombreCampo))
                    {
                        AddError(errors, "GAB_FIELD_UNKNOWN", $"Campo no reconocido: {requestField.NombreCampo}");
                    }
                }

                if (!context.Command.EvaluarCamposObligatorios)
                {
                    return;
                }

                foreach (var requiredField in metadata.Where(m => m.IsRequired))
                {
                    var requestField = requestFields.FirstOrDefault(f =>
                        string.Equals(f.NombreCampo, requiredField.FieldName, StringComparison.OrdinalIgnoreCase));

                    if (requestField == null || string.IsNullOrWhiteSpace(requestField.Valor))
                    {
                        _logger.LogWarning(
                            "Campo obligatorio faltante requestId={RequestId} campo={Campo}",
                            context.RequestId,
                            requiredField.FieldName);
                        AddError(errors, "GAB_REQUIRED_EMPTY", $"Campo obligatorio vacio: {requiredField.FieldName}");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error consultando metadata gabinete requestId={RequestId}", context.RequestId);
                AddError(errors, "GAB_FIELDS_NOT_FOUND", "Error consultando metadata de gabinete");
            }
        }
    }
}
