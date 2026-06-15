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
        private readonly ILogger<RadicacionCabinetIndexSourceService> _logger;

        public RadicacionCabinetIndexSourceService(
            IRadicacionExpedienteValueRepository expedienteRepository,
            IRadicacionDocumentoOrigenIndexRepository documentoOrigenRepository,
            ILogger<RadicacionCabinetIndexSourceService> logger)
        {
            _expedienteRepository = expedienteRepository;
            _documentoOrigenRepository = documentoOrigenRepository;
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
            var expedienteId = context.CommonContext.StorageExpediente?.IdExpediente;
            if (expedienteId.HasValue && expedienteId.Value > 0)
            {
                var expedienteResult = await _expedienteRepository.TryGetTrdHeredableAsync(
                    expedienteId.Value,
                    defaultDbAlias);

                LogSourceResult(context, expedienteResult);
                ValidateSourceResult(expedienteResult);

                if (expedienteResult.Status == RadicacionCabinetIndexSourceStatus.Found)
                {
                    return expedienteResult;
                }

                if (expedienteResult.Status == RadicacionCabinetIndexSourceStatus.TechnicalError
                    || expedienteResult.Status == RadicacionCabinetIndexSourceStatus.InvalidInput
                    || expedienteResult.Status == RadicacionCabinetIndexSourceStatus.Ambiguous)
                {
                    return expedienteResult;
                }

                accumulatedWarnings.AddRange(expedienteResult.Warnings);
            }

            var documentOrigin = TryReadDocumentOrigin(context.SpecializedPayload);
            if (documentOrigin == null)
            {
                accumulatedWarnings.Add("Documento origen no disponible en payload especializado RADICACION");
                return new RadicacionTrdHerenciaResult
                {
                    Status = RadicacionCabinetIndexSourceStatus.NotFound,
                    SourceName = "seed_frontend",
                    Warnings = accumulatedWarnings
                };
            }

            var documentResult = await _documentoOrigenRepository.TryGetTrdHeredableAsync(
                documentOrigin.NombreGabineteOrigen,
                documentOrigin.IdImagenOrigen,
                defaultDbAlias);

            LogSourceResult(context, documentResult);
            ValidateSourceResult(documentResult);

            if (accumulatedWarnings.Count == 0)
            {
                return documentResult;
            }

            return MergeWarnings(documentResult, accumulatedWarnings);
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
                && string.IsNullOrWhiteSpace(result.NombreSubSerie))
            {
                throw new InvalidOperationException("Resultado RADICACION inconsistente: Found sin campos TRD heredables");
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
                IdArea = result.IdArea,
                IdSerie = result.IdSerie,
                IdSubSerie = result.IdSubSerie,
                NombreArea = result.NombreArea,
                NombreSerie = result.NombreSerie,
                NombreSubSerie = result.NombreSubSerie,
                Warnings = warnings.Concat(result.Warnings).ToList(),
                ErrorCode = result.ErrorCode,
                ErrorMessage = result.ErrorMessage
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
            RadicacionTrdHerenciaResult result)
        {
            _logger.LogInformation(
                "RADICACION source resolved. requestId={RequestId} nombreGabinete={NombreGabinete} sourceName={SourceName} found={Found} fieldsResolved={FieldsResolved} errorCode={ErrorCode}",
                context.RequestId,
                context.CommonContext.NombreGabinete,
                result.SourceName,
                result.Found,
                CountResolvedFields(result),
                result.ErrorCode);
        }

        private static int CountResolvedFields(RadicacionTrdHerenciaResult result)
        {
            var total = 0;
            if (result.IdArea.HasValue || !string.IsNullOrWhiteSpace(result.NombreArea)) total++;
            if (result.IdSerie.HasValue || !string.IsNullOrWhiteSpace(result.NombreSerie)) total++;
            if (result.IdSubSerie.HasValue || !string.IsNullOrWhiteSpace(result.NombreSubSerie)) total++;
            return total;
        }

        private sealed record DocumentoOrigenPayload(string NombreGabineteOrigen, long IdImagenOrigen);
    }
}
