using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders.Radicacion;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders.Radicacion
{
    public sealed class RadicacionCabinetIndexProvider : IStorageCabinetIndexProvider
    {
        private const string ProviderKey = "RADICACION";
        private const string ProviderDisplayName = "RadicacionCabinetIndexProvider";
        private const string Version = "1.0.0";
        private const string SourceSeed = "REQUEST_SEED";

        private readonly IRadicacionCabinetIndexSourceService _sourceService;
        private readonly ILogger<RadicacionCabinetIndexProvider> _logger;

        public RadicacionCabinetIndexProvider(
            IRadicacionCabinetIndexSourceService sourceService,
            ILogger<RadicacionCabinetIndexProvider> logger)
        {
            _sourceService = sourceService;
            _logger = logger;
        }

        public string ProviderName => ProviderDisplayName;
        public string ProviderVersion => Version;
        public string SupportedProviderKey => ProviderKey;

        public async Task<StorageCabinetIndexResolution> BuildAsync(CabinetIndexProviderExecutionContext context)
        {
            var sw = Stopwatch.StartNew();
            ValidateContext(context);

            _logger.LogInformation(
                "RADICACION provider start requestId={RequestId} providerName={ProviderName} providerVersion={ProviderVersion} cabinetName={CabinetName} sourceModule={SourceModule}",
                context.RequestId,
                ProviderName,
                ProviderVersion,
                context.CommonContext.NombreGabinete,
                context.SourceModule);

            var trd = context.CommonContext.StorageTrd!;
            var sourceResult = await _sourceService.ResolveAsync(context, context.DefaultDbAlias!);
            ValidateSourceResult(sourceResult);

            var warnings = new List<string>(sourceResult.Warnings ?? Array.Empty<string>());
            var fields = new Dictionary<string, StorageCabinetIndexField>(StringComparer.OrdinalIgnoreCase);

            AddTrdFields(fields, warnings, sourceResult, trd);
            AddInheritedIndexFields(fields, sourceResult);
            AddFrontendDocumentType(fields, trd);
            ValidateGeneratedFields(fields);

            var resolution = new StorageCabinetIndexResolution
            {
                ProviderName = ProviderName,
                ProviderVersion = ProviderVersion,
                CabinetName = context.CommonContext.NombreGabinete.Trim(),
                SourceModule = ProviderKey,
                Fields = fields.Values.ToList(),
                Warnings = warnings,
                ResolvedExpediente = BuildResolvedExpediente(sourceResult),
                SourceTrace = sourceResult.SourceName
            };

            _logger.LogInformation(
                "RADICACION provider built requestId={RequestId} providerName={ProviderName} providerVersion={ProviderVersion} cabinetName={CabinetName} sourceModule={SourceModule} sourceName={SourceName} fieldsResolved={FieldsResolved} fieldSources={FieldSources} warningsCount={WarningsCount} durationMs={DurationMs}",
                context.RequestId,
                ProviderName,
                ProviderVersion,
                resolution.CabinetName,
                resolution.SourceModule,
                sourceResult.SourceName,
                resolution.Fields.Count,
                BuildFieldSourcesLog(resolution.Fields),
                resolution.Warnings.Count,
                sw.ElapsedMilliseconds);

            return resolution;
        }

        private static void AddTrdFields(
            IDictionary<string, StorageCabinetIndexField> fields,
            ICollection<string> warnings,
            RadicacionTrdHerenciaResult sourceResult,
            StorageTrdInputModel trd)
        {
            AddField(fields, warnings, "ID_AREA", ToText(sourceResult.IdArea), ToText(trd.IdArea), sourceResult.SourceName);
            AddField(fields, warnings, "ID_SERIE", ToText(sourceResult.IdSerie), ToText(trd.IdSerie), sourceResult.SourceName);
            AddField(fields, warnings, "ID_SUB_SERIE", ToText(sourceResult.IdSubSerie), ToText(trd.IdSubSerie), sourceResult.SourceName);
            AddField(fields, warnings, "NOMBREAREA", sourceResult.NombreArea, trd.NombreArea, sourceResult.SourceName);
            AddField(fields, warnings, "NOMBRESERIE", sourceResult.NombreSerie, trd.NombreSerie, sourceResult.SourceName);
            AddField(fields, warnings, "NOMBRESUBSERIE", sourceResult.NombreSubSerie, trd.NombreSubSerie, sourceResult.SourceName);
        }

        private static void AddField(
            IDictionary<string, StorageCabinetIndexField> fields,
            ICollection<string> warnings,
            string logicalName,
            string? sourceValue,
            string? seedValue,
            string sourceName)
        {
            var normalizedSource = Normalize(sourceValue);
            if (!string.IsNullOrWhiteSpace(normalizedSource))
            {
                fields[logicalName] = new StorageCabinetIndexField
                {
                    LogicalName = logicalName,
                    Value = normalizedSource,
                    Source = sourceName,
                    IsRequired = false
                };
                return;
            }

            var normalizedSeed = Normalize(seedValue);
            if (!string.IsNullOrWhiteSpace(normalizedSeed))
            {
                warnings.Add($"{logicalName} tomado desde seed frontend por ausencia en fuente RADICACION");
                fields[logicalName] = new StorageCabinetIndexField
                {
                    LogicalName = logicalName,
                    Value = normalizedSeed,
                    Source = SourceSeed,
                    IsRequired = false
                };
            }
        }

        private static void AddInheritedIndexFields(
            IDictionary<string, StorageCabinetIndexField> fields,
            RadicacionTrdHerenciaResult sourceResult)
        {
            foreach (var pair in sourceResult.IndexFields ?? new Dictionary<string, string>())
            {
                var logicalName = Normalize(pair.Key);
                var value = Normalize(pair.Value);
                if (string.IsNullOrWhiteSpace(logicalName) || string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (IsFrontendDocumentTypeField(logicalName))
                {
                    continue;
                }

                fields[logicalName] = new StorageCabinetIndexField
                {
                    LogicalName = logicalName,
                    Value = value,
                    Source = sourceResult.IndexFieldSources.TryGetValue(logicalName, out var source)
                        && !string.IsNullOrWhiteSpace(source)
                            ? source
                            : sourceResult.SourceName,
                    IsRequired = false
                };
            }
        }

        private static void AddFrontendDocumentType(
            IDictionary<string, StorageCabinetIndexField> fields,
            StorageTrdInputModel trd)
        {
            fields["ID_TIPODOCUMENTO"] = new StorageCabinetIndexField
            {
                LogicalName = "ID_TIPODOCUMENTO",
                Value = trd.IdTipoDocumento!.Value.ToString(),
                Source = SourceSeed,
                IsRequired = true
            };

            fields["TIPODOCUMENTO"] = new StorageCabinetIndexField
            {
                LogicalName = "TIPODOCUMENTO",
                Value = trd.NombreTipoDocumento!.Trim(),
                Source = SourceSeed,
                IsRequired = true
            };
        }

        private static void ValidateContext(CabinetIndexProviderExecutionContext context)
        {
            if (context == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "CabinetIndexProviderExecutionContext requerido");
            }

            if (context.CommonContext == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "CabinetIndexCommonContext requerido");
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "RequestId requerido");
            }

            if (string.IsNullOrWhiteSpace(context.DefaultDbAlias))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "DefaultDbAlias requerido");
            }

            if (string.IsNullOrWhiteSpace(context.CommonContext.NombreGabinete))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "NombreGabinete requerido");
            }

            if (context.Policy == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.PolicyNotFound, "Policy RADICACION requerida");
            }

            if (!string.Equals(context.SourceModule, ProviderKey, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(context.Policy.SourceModule, ProviderKey, StringComparison.OrdinalIgnoreCase))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.ParametersInvalid, "SourceModule RADICACION requerido");
            }

            var trd = context.CommonContext.StorageTrd;
            if (trd == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedInvalid, "StorageTrd requerido para RADICACION");
            }

            if (!trd.IdTipoDocumento.HasValue || trd.IdTipoDocumento.Value <= 0)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedInvalid, "IdTipoDocumento frontend requerido para RADICACION");
            }

            if (string.IsNullOrWhiteSpace(trd.NombreTipoDocumento))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.SeedInvalid, "NombreTipoDocumento frontend requerido para RADICACION");
            }
        }

        private static void ValidateSourceResult(RadicacionTrdHerenciaResult? result)
        {
            if (result == null)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "Resultado fuente RADICACION requerido");
            }

            if (result.Status == RadicacionCabinetIndexSourceStatus.TechnicalError
                || result.Status == RadicacionCabinetIndexSourceStatus.InvalidInput
                || result.Status == RadicacionCabinetIndexSourceStatus.Ambiguous)
            {
                throw CabinetIndexStorageValidation.Exception(
                    CabinetIndexErrorCatalog.EffectiveFieldsInvalid,
                    result.ErrorMessage ?? result.ErrorCode ?? "Fuente RADICACION invalida");
            }

            if (result.Found && !HasAnyTrdField(result))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "Fuente RADICACION Found sin campos heredables");
            }
        }

        private static void ValidateGeneratedFields(IReadOnlyDictionary<string, StorageCabinetIndexField> fields)
        {
            if (fields.Count == 0)
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "RADICACION no genero campos");
            }

            if (!fields.ContainsKey("ID_TIPODOCUMENTO") || !fields.ContainsKey("TIPODOCUMENTO"))
            {
                throw CabinetIndexStorageValidation.Exception(CabinetIndexErrorCatalog.EffectiveFieldsInvalid, "Tipo documental frontend no generado");
            }
        }

        private static bool HasAnyTrdField(RadicacionTrdHerenciaResult result)
        {
            return result.IdArea.HasValue
                || result.IdSerie.HasValue
                || result.IdSubSerie.HasValue
                || !string.IsNullOrWhiteSpace(result.NombreArea)
                || !string.IsNullOrWhiteSpace(result.NombreSerie)
                || !string.IsNullOrWhiteSpace(result.NombreSubSerie)
                || (result.IndexFields?.Count ?? 0) > 0;
        }

        private static bool IsFrontendDocumentTypeField(string logicalName)
        {
            return string.Equals(logicalName, "ID_TIPODOCUMENTO", StringComparison.OrdinalIgnoreCase)
                || string.Equals(logicalName, "TIPODOCUMENTO", StringComparison.OrdinalIgnoreCase);
        }

        private static StorageExpedienteInputModel? BuildResolvedExpediente(RadicacionTrdHerenciaResult sourceResult)
        {
            if (!sourceResult.IdExpediente.HasValue || sourceResult.IdExpediente.Value <= 0)
            {
                return null;
            }

            return new StorageExpedienteInputModel
            {
                IdExpediente = ToInt(sourceResult.IdExpediente),
                IdTipoExpediente = sourceResult.IdTipoExpediente ?? TryReadInt(sourceResult.IndexFields, "ID_TIPO_EXPEDIENTE"),
                IdTipoUnidadDocumental = sourceResult.IdTipoUnidadDocumental ?? TryReadInt(sourceResult.IndexFields, "ID_TIPO_UNIDAD_DOCUMENTAL"),
                IdClaseDocumento = TryReadInt(sourceResult.IndexFields, "ID_CLASE_DOCUMENTO"),
                NombreExpediente = sourceResult.Expediente ?? TryReadString(sourceResult.IndexFields, "EXPEDIENTE"),
                ClaseDocumento = TryReadString(sourceResult.IndexFields, "CLASEDOCUMENTO")
                    ?? TryReadString(sourceResult.IndexFields, "CLASEDOCUMENT")
            };
        }

        private static int? ToInt(long? value)
        {
            return value.HasValue && value.Value <= int.MaxValue && value.Value > 0
                ? (int)value.Value
                : null;
        }

        private static int? TryReadInt(IReadOnlyDictionary<string, string> fields, string name)
        {
            return fields.TryGetValue(name, out var value) && int.TryParse(value, out var parsed) && parsed > 0
                ? parsed
                : null;
        }

        private static string? TryReadString(IReadOnlyDictionary<string, string> fields, string name)
        {
            return fields.TryGetValue(name, out var value)
                ? Normalize(value)
                : null;
        }

        private static string? ToText(int? value)
        {
            return value.HasValue ? value.Value.ToString() : null;
        }

        private static string? Normalize(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string BuildFieldSourcesLog(IEnumerable<StorageCabinetIndexField> fields)
        {
            return string.Join(
                ";",
                fields
                    .Where(field => !string.IsNullOrWhiteSpace(field.LogicalName))
                    .OrderBy(field => field.LogicalName, StringComparer.OrdinalIgnoreCase)
                    .Select(field => field.LogicalName + "=" + (field.Source ?? "unknown")));
        }
    }
}
