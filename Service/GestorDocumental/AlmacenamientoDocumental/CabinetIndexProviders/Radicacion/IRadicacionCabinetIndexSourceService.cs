using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders.Radicacion;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders.Radicacion;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders.Radicacion
{
    public interface IRadicacionCabinetIndexSourceService
    {
        Task<RadicacionTrdHerenciaResult> ResolveAsync(
            CabinetIndexProviderExecutionContext context,
            string defaultDbAlias);
    }

    public sealed class RadicacionCabinetIndexSourceService : IRadicacionCabinetIndexSourceService
    {
        private readonly IRadicacionExpedienteValueRepository _expedienteRepository;
        private readonly IRadicacionDocumentoOrigenIndexRepository _documentoOrigenRepository;
        private readonly IRadicacionLegacySourceRepository _legacySourceRepository;
        private readonly IReadOnlyList<IRadicacionExpedienteResolverStrategy> _expedienteResolverStrategies;
        private readonly ILogger<RadicacionCabinetIndexSourceService> _logger;

        public RadicacionCabinetIndexSourceService(
            IRadicacionExpedienteValueRepository expedienteRepository,
            IRadicacionDocumentoOrigenIndexRepository documentoOrigenRepository,
            IRadicacionLegacySourceRepository legacySourceRepository,
            ILogger<RadicacionCabinetIndexSourceService> logger)
        {
            _expedienteRepository = expedienteRepository;
            _documentoOrigenRepository = documentoOrigenRepository;
            _legacySourceRepository = legacySourceRepository;
            _expedienteResolverStrategies =
            [
                new ExplicitExpedienteStrategy(expedienteRepository),
                new InternalRadicadoPlantillaStrategy(expedienteRepository, legacySourceRepository),
                new ProviderSpecificExternalStrategy(expedienteRepository, legacySourceRepository),
                new WorkflowRelationStrategy(expedienteRepository, legacySourceRepository),
                new DocumentoOrigenGabineteStrategy(expedienteRepository, documentoOrigenRepository, legacySourceRepository)
            ];
            _logger = logger;
        }

        public async Task<RadicacionTrdHerenciaResult> ResolveAsync(
            CabinetIndexProviderExecutionContext context,
            string defaultDbAlias)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return InvalidInput("DefaultDbAlias requerido");
            }

            var accumulatedWarnings = new List<string>();
            var radicado = context.CommonContext.StorageInventario?.Radicado;
            var legacyIndexFields = await TryGetLegacyPlantillaFieldsAsync(context, radicado, defaultDbAlias, accumulatedWarnings);

            var strategyContext = new RadicacionExpedienteStrategyContext(
                context,
                defaultDbAlias,
                radicado,
                accumulatedWarnings);

            foreach (var strategy in _expedienteResolverStrategies.OrderBy(strategy => strategy.Priority))
            {
                if (!strategy.CanResolve(strategyContext))
                {
                    continue;
                }

                var result = await strategy.ResolveAsync(strategyContext);
                if (result == null)
                {
                    continue;
                }

                LogSourceResult(context, result, strategy.Name);
                ValidateSourceResult(result);

                if (result.Status == RadicacionCabinetIndexSourceStatus.Found)
                {
                    return MergeSourceResults(
                        result,
                        BuildLegacyIndexResult(legacyIndexFields),
                        accumulatedWarnings);
                }

                if (result.Status == RadicacionCabinetIndexSourceStatus.TechnicalError
                    || result.Status == RadicacionCabinetIndexSourceStatus.InvalidInput
                    || result.Status == RadicacionCabinetIndexSourceStatus.Ambiguous)
                {
                    return result;
                }

                foreach (var warning in result.Warnings)
                {
                    accumulatedWarnings.Add(warning);
                }
            }

            if (legacyIndexFields.Fields.Count > 0)
            {
                return MergeWarnings(BuildLegacyIndexResult(legacyIndexFields), accumulatedWarnings);
            }

            if (!accumulatedWarnings.Any(warning => warning.Contains("Documento origen no disponible", StringComparison.OrdinalIgnoreCase)))
            {
                accumulatedWarnings.Add("Documento origen no disponible en contexto RADICACION ni payload especializado");
            }

            return new RadicacionTrdHerenciaResult
            {
                Status = RadicacionCabinetIndexSourceStatus.NotFound,
                SourceName = "radicacion_legacy_context",
                Warnings = accumulatedWarnings
            };
        }

        private static DocumentoOrigenPayload? TryReadDocumentOrigin(JsonElement? payload)
        {
            if (!payload.HasValue || payload.Value.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var root = payload.Value;
            var nombreGabineteOrigen = TryReadString(root, "nombreGabineteOrigen")
                ?? TryReadString(root, "NombreGabineteOrigen")
                ?? TryReadString(root, "gabineteOrigen")
                ?? TryReadString(root, "GabineteOrigen");

            var idImagenOrigen = TryReadLong(root, "idImagenOrigen")
                ?? TryReadLong(root, "IdImagenOrigen")
                ?? TryReadLong(root, "idDocumentoOrigen")
                ?? TryReadLong(root, "IdDocumentoOrigen");

            if (string.IsNullOrWhiteSpace(nombreGabineteOrigen) || !idImagenOrigen.HasValue)
            {
                return null;
            }

            return new DocumentoOrigenPayload(nombreGabineteOrigen.Trim(), idImagenOrigen.Value);
        }

        private async Task<LegacyIndexFields> TryGetLegacyPlantillaFieldsAsync(
            CabinetIndexProviderExecutionContext context,
            string? radicado,
            string defaultDbAlias,
            List<string> warnings)
        {
            var fallback = BuildRadicadoFallbackFields(radicado);
            var fallbackSources = BuildRadicadoFallbackSources(fallback);
            try
            {
                var fields = new Dictionary<string, string>(fallback, StringComparer.OrdinalIgnoreCase);
                var sources = new Dictionary<string, string>(fallbackSources, StringComparer.OrdinalIgnoreCase);
                var legacyFields = await _legacySourceRepository.TryGetPlantillaGabineteIndexFieldsAsync(
                    context.CommonContext.NombreGabinete,
                    radicado,
                    defaultDbAlias);

                foreach (var pair in legacyFields)
                {
                    if (!string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
                    {
                        var logicalName = pair.Key.Trim();
                        fields[logicalName] = pair.Value.Trim();
                        sources[logicalName] = "legacy.plantilla_gabinete";
                    }
                }

                return new LegacyIndexFields(fields, sources);
            }
            catch (Exception ex)
            {
                warnings.Add("Campos plantilla-radicacion no aplicados: " + ex.Message);
                return new LegacyIndexFields(fallback, fallbackSources);
            }
        }

        private async Task<DocumentoOrigenPayload?> TryResolveDocumentOriginAsync(
            CabinetIndexProviderExecutionContext context,
            string defaultDbAlias,
            List<string> warnings)
        {
            try
            {
                var resolved = await _legacySourceRepository.TryResolveDocumentoOrigenAsync(
                    context.CommonContext.StorageAnexoRespuesta?.IdRespuestaRadicado,
                    context.CommonContext.StorageWorkflow?.IdTareaWorkflow,
                    defaultDbAlias);

                warnings.AddRange(resolved.Warnings);
                if (resolved.Found
                    && !string.IsNullOrWhiteSpace(resolved.NombreGabineteOrigen)
                    && resolved.IdImagenOrigen.HasValue)
                {
                    return new DocumentoOrigenPayload(
                        resolved.NombreGabineteOrigen,
                        resolved.IdImagenOrigen.Value);
                }
            }
            catch (Exception ex)
            {
                warnings.Add("Documento origen legacy no resuelto: " + ex.Message);
            }

            return null;
        }

        private static string? TryReadString(JsonElement? payload, string propertyName)
        {
            return payload.HasValue && payload.Value.ValueKind == JsonValueKind.Object
                ? TryReadString(payload.Value, propertyName)
                : null;
        }

        private static RadicacionTrdHerenciaResult BuildLegacyIndexResult(LegacyIndexFields indexFields)
        {
            return new RadicacionTrdHerenciaResult
            {
                Status = indexFields.Fields.Count > 0
                    ? RadicacionCabinetIndexSourceStatus.Found
                    : RadicacionCabinetIndexSourceStatus.NotFound,
                SourceName = "radicacion_legacy_index",
                IndexFields = indexFields.Fields,
                IndexFieldSources = indexFields.Sources
            };
        }

        private static IReadOnlyDictionary<string, string> BuildRadicadoFallbackFields(string? radicado)
        {
            var normalized = string.IsNullOrWhiteSpace(radicado) ? null : radicado.Trim();
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["RADICADO"] = normalized,
                ["ENLASE"] = normalized
            };
        }

        private static IReadOnlyDictionary<string, string> BuildRadicadoFallbackSources(
            IReadOnlyDictionary<string, string> fields)
        {
            var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var field in fields.Keys)
            {
                sources[field] = "inventario.radicado";
            }

            return sources;
        }

        private static string? TryReadString(JsonElement root, string propertyName)
        {
            return root.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }

        private static long? TryReadLong(JsonElement root, string propertyName)
        {
            if (!root.TryGetProperty(propertyName, out var value))
            {
                return null;
            }

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var numericValue))
            {
                return numericValue;
            }

            if (value.ValueKind == JsonValueKind.String
                && long.TryParse(value.GetString(), out var stringValue))
            {
                return stringValue;
            }

            return null;
        }

        private static void ValidateSourceResult(RadicacionTrdHerenciaResult result)
        {
            if (result.Status == RadicacionCabinetIndexSourceStatus.NotFound && !string.IsNullOrWhiteSpace(result.ErrorCode))
            {
                throw new InvalidOperationException("Resultado RADICACION inconsistente: NotFound no puede tener ErrorCode tecnico");
            }

            if (result.Status == RadicacionCabinetIndexSourceStatus.TechnicalError && result.Found)
            {
                throw new InvalidOperationException("Resultado RADICACION inconsistente: TechnicalError no puede ser Found");
            }

            if (result.Found
                && !result.IdArea.HasValue
                && !result.IdSerie.HasValue
                && !result.IdSubSerie.HasValue
                && string.IsNullOrWhiteSpace(result.NombreArea)
                && string.IsNullOrWhiteSpace(result.NombreSerie)
                && string.IsNullOrWhiteSpace(result.NombreSubSerie)
                && (result.IndexFields?.Count ?? 0) == 0)
            {
                throw new InvalidOperationException("Resultado RADICACION inconsistente: Found sin campos heredables");
            }
        }

        private static RadicacionTrdHerenciaResult MergeWarnings(
            RadicacionTrdHerenciaResult result,
            IReadOnlyCollection<string> warnings)
        {
            return new RadicacionTrdHerenciaResult
            {
                Status = result.Status,
                SourceName = result.SourceName,
                IdExpediente = result.IdExpediente,
                IdTipoExpediente = result.IdTipoExpediente,
                IdTipoUnidadDocumental = result.IdTipoUnidadDocumental,
                Expediente = result.Expediente,
                IdArea = result.IdArea,
                IdSerie = result.IdSerie,
                IdSubSerie = result.IdSubSerie,
                NombreArea = result.NombreArea,
                NombreSerie = result.NombreSerie,
                NombreSubSerie = result.NombreSubSerie,
                IndexFields = result.IndexFields,
                IndexFieldSources = result.IndexFieldSources,
                Warnings = warnings.Concat(result.Warnings).ToList(),
                ErrorCode = result.ErrorCode,
                ErrorMessage = result.ErrorMessage
            };
        }

        private static RadicacionTrdHerenciaResult MergeSourceResults(
            RadicacionTrdHerenciaResult primary,
            RadicacionTrdHerenciaResult fallback,
            IReadOnlyCollection<string> previousWarnings)
        {
            var indexFields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in fallback.IndexFields)
            {
                indexFields[pair.Key] = pair.Value;
            }

            var fieldSources = new Dictionary<string, string>(fallback.IndexFieldSources, StringComparer.OrdinalIgnoreCase);
            foreach (var pair in primary.IndexFields)
            {
                indexFields[pair.Key] = pair.Value;
                if (primary.IndexFieldSources.TryGetValue(pair.Key, out var source)
                    && !string.IsNullOrWhiteSpace(source))
                {
                    fieldSources[pair.Key] = source;
                }
                else
                {
                    fieldSources[pair.Key] = primary.SourceName;
                }
            }

            return new RadicacionTrdHerenciaResult
            {
                Status = primary.Status,
                SourceName = primary.SourceName,
                IdExpediente = primary.IdExpediente ?? fallback.IdExpediente,
                IdTipoExpediente = primary.IdTipoExpediente ?? fallback.IdTipoExpediente,
                IdTipoUnidadDocumental = primary.IdTipoUnidadDocumental ?? fallback.IdTipoUnidadDocumental,
                Expediente = primary.Expediente ?? fallback.Expediente,
                IdArea = primary.IdArea ?? fallback.IdArea,
                IdSerie = primary.IdSerie ?? fallback.IdSerie,
                IdSubSerie = primary.IdSubSerie ?? fallback.IdSubSerie,
                NombreArea = primary.NombreArea ?? fallback.NombreArea,
                NombreSerie = primary.NombreSerie ?? fallback.NombreSerie,
                NombreSubSerie = primary.NombreSubSerie ?? fallback.NombreSubSerie,
                IndexFields = indexFields,
                IndexFieldSources = fieldSources,
                Warnings = previousWarnings
                    .Concat(fallback.Warnings)
                    .Concat(primary.Warnings)
                    .ToList(),
                ErrorCode = primary.ErrorCode,
                ErrorMessage = primary.ErrorMessage
            };
        }

        private static RadicacionTrdHerenciaResult InvalidInput(string message)
        {
            return new RadicacionTrdHerenciaResult
            {
                Status = RadicacionCabinetIndexSourceStatus.InvalidInput,
                SourceName = "radicacion_source_service",
                ErrorCode = "RADICACION_SOURCE_INVALID_INPUT",
                ErrorMessage = message
            };
        }

        private void LogSourceResult(
            CabinetIndexProviderExecutionContext context,
            RadicacionTrdHerenciaResult result,
            string? strategyName = null)
        {
            _logger.LogInformation(
                "RADICACION source resolved. requestId={RequestId} nombreGabinete={NombreGabinete} strategyName={StrategyName} sourceName={SourceName} found={Found} idExpediente={IdExpediente} fieldsResolved={FieldsResolved} errorCode={ErrorCode}",
                context.RequestId,
                context.CommonContext.NombreGabinete,
                strategyName,
                result.SourceName,
                result.Found,
                result.IdExpediente,
                CountResolvedFields(result),
                result.ErrorCode);
        }

        private static int CountResolvedFields(RadicacionTrdHerenciaResult result)
        {
            var total = 0;
            if (result.IdArea.HasValue || !string.IsNullOrWhiteSpace(result.NombreArea)) total++;
            if (result.IdSerie.HasValue || !string.IsNullOrWhiteSpace(result.NombreSerie)) total++;
            if (result.IdSubSerie.HasValue || !string.IsNullOrWhiteSpace(result.NombreSubSerie)) total++;
            total += result.IndexFields?.Count ?? 0;
            return total;
        }

        private sealed record DocumentoOrigenPayload(string NombreGabineteOrigen, long IdImagenOrigen);

        private sealed record LegacyIndexFields(
            IReadOnlyDictionary<string, string> Fields,
            IReadOnlyDictionary<string, string> Sources);

        private sealed record RadicacionExpedienteStrategyContext(
            CabinetIndexProviderExecutionContext ExecutionContext,
            string DefaultDbAlias,
            string? Radicado,
            List<string> Warnings);

        private interface IRadicacionExpedienteResolverStrategy
        {
            string Name { get; }
            int Priority { get; }
            bool CanResolve(RadicacionExpedienteStrategyContext context);
            Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context);
        }

        private abstract class RadicacionExpedienteResolverStrategyBase : IRadicacionExpedienteResolverStrategy
        {
            private readonly IRadicacionExpedienteValueRepository _expedienteRepository;

            protected RadicacionExpedienteResolverStrategyBase(IRadicacionExpedienteValueRepository expedienteRepository)
            {
                _expedienteRepository = expedienteRepository;
            }

            public abstract string Name { get; }
            public abstract int Priority { get; }
            public abstract bool CanResolve(RadicacionExpedienteStrategyContext context);
            public abstract Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context);

            protected Task<RadicacionTrdHerenciaResult> ResolveExpedienteAsync(
                RadicacionExpedienteStrategyContext context,
                long idExpediente)
            {
                return _expedienteRepository.TryGetTrdHeredableAsync(
                    idExpediente,
                    context.ExecutionContext.CommonContext.NombreGabinete,
                    context.DefaultDbAlias);
            }
        }

        private sealed class ExplicitExpedienteStrategy : RadicacionExpedienteResolverStrategyBase
        {
            public ExplicitExpedienteStrategy(IRadicacionExpedienteValueRepository expedienteRepository)
                : base(expedienteRepository)
            {
            }

            public override string Name => "explicit_expediente";
            public override int Priority => 10;

            public override bool CanResolve(RadicacionExpedienteStrategyContext context)
            {
                return context.ExecutionContext.CommonContext.StorageExpediente?.IdExpediente > 0;
            }

            public override Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context)
            {
                return ResolveExpedienteAsync(
                    context,
                    context.ExecutionContext.CommonContext.StorageExpediente!.IdExpediente!.Value)
                    .ContinueWith<RadicacionTrdHerenciaResult?>(task => task.Result);
            }
        }

        private sealed class InternalRadicadoPlantillaStrategy : RadicacionExpedienteResolverStrategyBase
        {
            private readonly IRadicacionLegacySourceRepository _legacySourceRepository;

            public InternalRadicadoPlantillaStrategy(
                IRadicacionExpedienteValueRepository expedienteRepository,
                IRadicacionLegacySourceRepository legacySourceRepository)
                : base(expedienteRepository)
            {
                _legacySourceRepository = legacySourceRepository;
            }

            public override string Name => "internal_radicado_plantilla";
            public override int Priority => 20;

            public override bool CanResolve(RadicacionExpedienteStrategyContext context)
            {
                return !string.IsNullOrWhiteSpace(context.Radicado);
            }

            public override async Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context)
            {
                var idExpediente = await _legacySourceRepository.TryResolveExpedienteFromInternalRadicadoAsync(
                    context.Radicado,
                    context.DefaultDbAlias);

                return idExpediente.HasValue && idExpediente.Value > 0
                    ? await ResolveExpedienteAsync(context, idExpediente.Value)
                    : null;
            }
        }

        private sealed class ProviderSpecificExternalStrategy : RadicacionExpedienteResolverStrategyBase
        {
            private readonly IRadicacionLegacySourceRepository _legacySourceRepository;

            public ProviderSpecificExternalStrategy(
                IRadicacionExpedienteValueRepository expedienteRepository,
                IRadicacionLegacySourceRepository legacySourceRepository)
                : base(expedienteRepository)
            {
                _legacySourceRepository = legacySourceRepository;
            }

            public override string Name => "provider_specific_external";
            public override int Priority => 30;

            public override bool CanResolve(RadicacionExpedienteStrategyContext context)
            {
                return !string.IsNullOrWhiteSpace(ReadString(context, "ProveedorExterno"))
                    || !string.IsNullOrWhiteSpace(ReadString(context, "proveedorExterno"))
                    || !string.IsNullOrWhiteSpace(ReadString(context, "MatriculaSII"))
                    || !string.IsNullOrWhiteSpace(ReadString(context, "matriculaSii"))
                    || !string.IsNullOrWhiteSpace(ReadString(context, "RadicadoExterno"))
                    || !string.IsNullOrWhiteSpace(ReadString(context, "radicadoExterno"));
            }

            public override async Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context)
            {
                var idExpediente = await _legacySourceRepository.TryResolveExpedienteFromProviderExternalAsync(
                    context.ExecutionContext.CommonContext.NombreGabinete,
                    ReadString(context, "ProveedorExterno") ?? ReadString(context, "proveedorExterno"),
                    context.Radicado,
                    ReadString(context, "RadicadoExterno") ?? ReadString(context, "radicadoExterno"),
                    ReadString(context, "MatriculaSII") ?? ReadString(context, "matriculaSii"),
                    context.DefaultDbAlias);

                return idExpediente.HasValue && idExpediente.Value > 0
                    ? await ResolveExpedienteAsync(context, idExpediente.Value)
                    : null;
            }
        }

        private sealed class WorkflowRelationStrategy : RadicacionExpedienteResolverStrategyBase
        {
            private readonly IRadicacionLegacySourceRepository _legacySourceRepository;

            public WorkflowRelationStrategy(
                IRadicacionExpedienteValueRepository expedienteRepository,
                IRadicacionLegacySourceRepository legacySourceRepository)
                : base(expedienteRepository)
            {
                _legacySourceRepository = legacySourceRepository;
            }

            public override string Name => "workflow_relation";
            public override int Priority => 40;

            public override bool CanResolve(RadicacionExpedienteStrategyContext context)
            {
                return context.ExecutionContext.CommonContext.StorageWorkflow?.IdTareaWorkflow > 0
                    && context.ExecutionContext.CommonContext.StorageWorkflow?.IdRutaWorkflow > 0;
            }

            public override async Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context)
            {
                var workflow = context.ExecutionContext.CommonContext.StorageWorkflow!;
                var idExpediente = await _legacySourceRepository.TryResolveExpedienteFromWorkflowRelationAsync(
                    workflow.IdTareaWorkflow,
                    workflow.IdRutaWorkflow,
                    context.DefaultDbAlias);

                return idExpediente.HasValue && idExpediente.Value > 0
                    ? await ResolveExpedienteAsync(context, idExpediente.Value)
                    : null;
            }
        }

        private sealed class DocumentoOrigenGabineteStrategy : RadicacionExpedienteResolverStrategyBase
        {
            private readonly IRadicacionDocumentoOrigenIndexRepository _documentoOrigenRepository;
            private readonly IRadicacionLegacySourceRepository _legacySourceRepository;

            public DocumentoOrigenGabineteStrategy(
                IRadicacionExpedienteValueRepository expedienteRepository,
                IRadicacionDocumentoOrigenIndexRepository documentoOrigenRepository,
                IRadicacionLegacySourceRepository legacySourceRepository)
                : base(expedienteRepository)
            {
                _documentoOrigenRepository = documentoOrigenRepository;
                _legacySourceRepository = legacySourceRepository;
            }

            public override string Name => "documento_origen_gabinete";
            public override int Priority => 50;

            public override bool CanResolve(RadicacionExpedienteStrategyContext context)
            {
                return context.ExecutionContext.CommonContext.StorageAnexoRespuesta?.IdRespuestaRadicado > 0
                    || context.ExecutionContext.CommonContext.StorageWorkflow?.IdTareaWorkflow > 0
                    || TryReadDocumentOrigin(context.ExecutionContext.SpecializedPayload) != null;
            }

            public override async Task<RadicacionTrdHerenciaResult?> ResolveAsync(RadicacionExpedienteStrategyContext context)
            {
                DocumentoOrigenPayload? documentOrigin = null;
                try
                {
                    var resolved = await _legacySourceRepository.TryResolveDocumentoOrigenAsync(
                        context.ExecutionContext.CommonContext.StorageAnexoRespuesta?.IdRespuestaRadicado,
                        context.ExecutionContext.CommonContext.StorageWorkflow?.IdTareaWorkflow,
                        context.DefaultDbAlias);

                    context.Warnings.AddRange(resolved.Warnings);
                    if (resolved.Found
                        && !string.IsNullOrWhiteSpace(resolved.NombreGabineteOrigen)
                        && resolved.IdImagenOrigen.HasValue)
                    {
                        documentOrigin = new DocumentoOrigenPayload(
                            resolved.NombreGabineteOrigen,
                            resolved.IdImagenOrigen.Value);
                    }
                }
                catch (Exception ex)
                {
                    context.Warnings.Add("Documento origen legacy no resuelto: " + ex.Message);
                }

                documentOrigin ??= TryReadDocumentOrigin(context.ExecutionContext.SpecializedPayload);
                if (documentOrigin == null)
                {
                    context.Warnings.Add("Documento origen no disponible en contexto RADICACION ni payload especializado");
                    return null;
                }

                var documentResult = await _documentoOrigenRepository.TryGetTrdHeredableAsync(
                    documentOrigin.NombreGabineteOrigen,
                    documentOrigin.IdImagenOrigen,
                    context.DefaultDbAlias);

                if (documentResult.Status != RadicacionCabinetIndexSourceStatus.Found
                    || !documentResult.IdExpediente.HasValue
                    || documentResult.IdExpediente.Value <= 0)
                {
                    return documentResult;
                }

                var expedienteResult = await ResolveExpedienteAsync(context, documentResult.IdExpediente.Value);
                return expedienteResult.Status == RadicacionCabinetIndexSourceStatus.Found
                    ? MergeSourceResults(expedienteResult, documentResult, [])
                    : expedienteResult;
            }
        }

        private static string? ReadString(RadicacionExpedienteStrategyContext context, string propertyName)
        {
            return TryReadString(context.ExecutionContext.SpecializedPayload, propertyName);
        }
    }
}
