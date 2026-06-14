using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation
{
    public sealed class GabineteRequiredFieldsValidator : BaseStorageValidator
    {
        private static readonly string[] SupportedTypes = ["VARCHAR", "CHAR", "INT", "DATE", "DATETIME", "TEXT", "LONGTEXT"];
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

                var requestFields = (context.StorageEffectiveCamposIndexacion.Count > 0
                        ? context.StorageEffectiveCamposIndexacion
                        : context.Command.StorageCamposIndexacion ?? Array.Empty<StorageIndexFieldInputModel>())
                    .ToList();

                var metadataByName = metadata
                    .Where(m => !string.IsNullOrWhiteSpace(m.FieldName))
                    .ToDictionary(m => m.FieldName, m => m, StringComparer.OrdinalIgnoreCase);

                foreach (var requestField in requestFields)
                {
                    if (!metadataByName.TryGetValue(requestField.NombreCampo, out var fieldMetadata))
                    {
                        AddError(errors, "GAB_FIELD_UNKNOWN", $"Campo no reconocido: {requestField.NombreCampo}");
                        continue;
                    }

                    if (!fieldMetadata.IsPhysicalColumnPresent)
                    {
                        AddError(errors, "GAB_SCHEMA_MISMATCH", $"Campo no existe fisicamente en tabla: {fieldMetadata.FieldName}");
                    }

                    ValidateTypeAndLength(fieldMetadata, requestField.Valor, errors);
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

        private static void ValidateTypeAndLength(
            GabineteFieldMetadata metadata,
            string? value,
            List<StorageError> errors)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var normalizedType = metadata.NormalizedType?.Trim().ToUpperInvariant() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalizedType))
            {
                return;
            }

            if (!SupportedTypes.Contains(normalizedType, StringComparer.Ordinal))
            {
                AddError(errors, "GAB_TYPE_UNSUPPORTED", $"Tipo no soportado para campo {metadata.FieldName}: {metadata.DeclaredType}");
                return;
            }

            if (!IsCompatibleValue(normalizedType, value))
            {
                AddError(errors, "GAB_FIELD_TYPE_INVALID", $"Tipo invalido para campo {metadata.FieldName}: esperado {normalizedType}");
                return;
            }

            if ((normalizedType is "VARCHAR" or "CHAR")
                && metadata.MaxLength.HasValue
                && value.Length > metadata.MaxLength.Value)
            {
                AddError(
                    errors,
                    "GAB_FIELD_LENGTH_INVALID",
                    $"Longitud invalida para campo {metadata.FieldName}: max {metadata.MaxLength.Value}");
            }
        }

        private static bool IsCompatibleValue(string normalizedType, string value)
        {
            switch (normalizedType)
            {
                case "INT":
                    return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
                case "DATE":
                    return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                        || DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out _);
                case "DATETIME":
                    return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                        || DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out _);
                case "VARCHAR":
                case "CHAR":
                case "TEXT":
                case "LONGTEXT":
                    return true;
                default:
                    return false;
            }
        }
    }
}
