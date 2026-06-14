using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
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
    public sealed class CabinetIndexSeedEnvelopeValidationService : ICabinetIndexSeedEnvelopeValidationService
    {
        private static readonly Regex SemVerRegex = new(@"^\d+\.\d+\.\d+$", RegexOptions.Compiled);
        private static readonly string[] CommonPayloadProperties =
        [
            "NombreGabinete",
            "RutaTemporalId",
            "NombreDocumento",
            "RequestId",
            "Documentos",
            "CamposIndexacion",
            "Inventario",
            "Trd",
            "Expediente",
            "Workflow",
            "AnexoRespuesta",
            "FullText",
            "NumeroPaginasDeclaradas",
            "IdRespuestaRadicado",
            "IdTareaWorkflow",
            "IdRutaWorkflow",
            "IdExpediente",
            "IdTipoDocumento",
            "NombreTipoDocumento",
            "IdArea",
            "IdSerie",
            "IdSubSerie",
            "NombreArea",
            "NombreSerie",
            "NombreSubSerie"
        ];

        public void Validate(StorageContext context, StorageCabinetIndexProviderPolicy? policy = null)
        {
            if (context == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedInvalid, "StorageContext requerido");
            }

            var seed = context.StorageCabinetIndexSeed ?? context.Command?.StorageCabinetIndexSeed;
            if (seed == null)
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(seed.ProviderKey))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedProviderRequired, "CabinetIndexSeed.ProviderKey requerido");
            }

            if (string.IsNullOrWhiteSpace(seed.Version) || !SemVerRegex.IsMatch(seed.Version.Trim()))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedVersionUnsupported, "CabinetIndexSeed.Version debe usar semver estricto");
            }

            ValidatePayload(seed.Payload, policy?.PayloadDescriptor);
        }

        private static void ValidatePayload(JsonElement? payload, CabinetIndexSpecializedPayloadDescriptor? descriptor)
        {
            if (payload == null)
            {
                if (descriptor?.AllowNullPayload == false)
                {
                    throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedPayloadInvalid, "CabinetIndexSeed.Payload requerido para el provider");
                }

                return;
            }

            if (payload.Value.ValueKind != JsonValueKind.Object)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedPayloadInvalid, "CabinetIndexSeed.Payload debe ser un objeto JSON");
            }

            var payloadBytes = Encoding.UTF8.GetByteCount(payload.Value.GetRawText());
            var maxPayloadBytes = descriptor?.MaxPayloadBytes ?? 16 * 1024;
            if (payloadBytes > maxPayloadBytes)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedPayloadInvalid, "CabinetIndexSeed.Payload excede el tamano permitido");
            }

            foreach (var property in payload.Value.EnumerateObject())
            {
                ValidatePropertyName(property.Name, descriptor);
            }
        }

        private static void ValidatePropertyName(string propertyName, CabinetIndexSpecializedPayloadDescriptor? descriptor)
        {
            if (CommonPayloadProperties.Contains(propertyName, StringComparer.OrdinalIgnoreCase)
                || descriptor?.ForbiddenCommonProperties.Contains(propertyName, StringComparer.OrdinalIgnoreCase) == true)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.SeedPayloadInvalid,
                    $"CabinetIndexSeed.Payload no debe duplicar el dato comun {propertyName}");
            }

            if (propertyName.Contains("Column", StringComparison.OrdinalIgnoreCase)
                || propertyName.Contains("Physical", StringComparison.OrdinalIgnoreCase)
                || propertyName.Contains("Sql", StringComparison.OrdinalIgnoreCase))
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.SeedPayloadInvalid,
                    $"CabinetIndexSeed.Payload contiene propiedad fisica o SQL no permitida: {propertyName}");
            }

            if (descriptor?.AllowedProperties.Count > 0
                && !descriptor.AllowedProperties.Contains(propertyName, StringComparer.OrdinalIgnoreCase))
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.SeedPayloadInvalid,
                    $"CabinetIndexSeed.Payload contiene propiedad no soportada por el provider: {propertyName}");
            }
        }
    }
}
