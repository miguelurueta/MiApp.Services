using System.Diagnostics;
using MiApp.DTOs.DTOs.Common;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales
{
    public interface IServiceSolicitaListaTipologiasDocumentales
    {
        Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaTipologiasDocumentalesAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null);
    }

    public sealed class ServiceSolicitaListaTipologiasDocumentales : IServiceSolicitaListaTipologiasDocumentales
    {
        private const string ContextoProduccion = "PRODUCCION";
        private const string ContextoRadicacion = "RADICACION";
        private const string ContextoWorkflow = "WORKFLOW";
        private const string ContextoTrdSerie = "TRD_SERIE";
        private const string ContextoTrdSubSerie = "TRD_SUBSERIE";
        private const string ContextoMigracion = "MIGRACION";

        private static readonly HashSet<string> ContextosValidos = new(StringComparer.OrdinalIgnoreCase)
        {
            ContextoProduccion,
            ContextoRadicacion,
            ContextoWorkflow,
            ContextoTrdSerie,
            ContextoTrdSubSerie,
            ContextoMigracion
        };

        private readonly ISolicitaListaTipologiasDocumentalesRepository _repository;
        private readonly ILogger<ServiceSolicitaListaTipologiasDocumentales> _logger;

        public ServiceSolicitaListaTipologiasDocumentales(
            ISolicitaListaTipologiasDocumentalesRepository repository,
            ILogger<ServiceSolicitaListaTipologiasDocumentales> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaTipologiasDocumentalesAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var sw = Stopwatch.StartNew();
            var effectiveRequestId = TipologiasDocumentalesErrorResponseFactory.EnsureRequestId(requestId);

            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation(TipologiasDocumentalesErrorCatalog.AliasRequired, effectiveRequestId, "defaulalias");
                }

                var normalizedContext = NormalizeContext(request?.Contexto);
                if (string.IsNullOrWhiteSpace(normalizedContext))
                {
                    return Validation(TipologiasDocumentalesErrorCatalog.ContextRequired, effectiveRequestId, "contexto");
                }

                if (!ContextosValidos.Contains(normalizedContext))
                {
                    return Validation(TipologiasDocumentalesErrorCatalog.ContextInvalid, effectiveRequestId, "contexto");
                }

                var parameterValidation = ValidateRequiredParameters(request!, normalizedContext);
                if (parameterValidation != null)
                {
                    _logger.LogWarning(
                        "TipologiasDocumentales validation failed requestId={RequestId} usuarioId={UsuarioId} contexto={Contexto} alias={Alias} stage={Stage} errorCode={ErrorCode}",
                        effectiveRequestId,
                        usuarioId,
                        normalizedContext,
                        defaultDbAlias,
                        "service.validation",
                        TipologiasDocumentalesErrorCatalog.ParameterRequired);

                    return Validation(TipologiasDocumentalesErrorCatalog.ParameterRequired, effectiveRequestId, parameterValidation);
                }

                _logger.LogInformation(
                    "TipologiasDocumentales service query requestId={RequestId} usuarioId={UsuarioId} contexto={Contexto} alias={Alias} stage={Stage}",
                    effectiveRequestId,
                    usuarioId,
                    normalizedContext,
                    defaultDbAlias,
                    "service.repository");

                var rows = await DispatchAsync(request!, normalizedContext, defaultDbAlias.Trim(), effectiveRequestId);

                // Todos los contextos devuelven tipo_doc_series.Id_Tipo_Doc_Series porque es el identificador canonico nuevo para carga documental; ID_TIPO_DOCUMENTAL_CHEQUEO solo pertenece a la lista legacy de chequeo y no forma parte del contrato publico.
                var data = rows
                    .Where(row => row.Id > 0)
                    .GroupBy(row => row.Id)
                    .Select(group => group.First())
                    .OrderBy(row => row.Descripcion, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var metaStatus = data.Count == 0 ? "empty" : "success";
                _logger.LogInformation(
                    "TipologiasDocumentales service result requestId={RequestId} usuarioId={UsuarioId} contexto={Contexto} alias={Alias} stage={Stage} durationMs={DurationMs} metaStatus={MetaStatus} rows={Rows}",
                    effectiveRequestId,
                    usuarioId,
                    normalizedContext,
                    defaultDbAlias,
                    "service.result",
                    sw.ElapsedMilliseconds,
                    metaStatus,
                    data.Count);

                return new AppResponses<List<ResponseDropdownDto>>
                {
                    success = true,
                    message = data.Count == 0 ? "Sin resultados" : "YES",
                    data = data,
                    meta = new AppMeta
                    {
                        Status = metaStatus,
                        RequestId = effectiveRequestId,
                        Total = data.Count
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "TipologiasDocumentales service error requestId={RequestId} usuarioId={UsuarioId} contexto={Contexto} alias={Alias} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode}",
                    effectiveRequestId,
                    usuarioId,
                    request?.Contexto,
                    defaultDbAlias,
                    "service.exception",
                    sw.ElapsedMilliseconds,
                    TipologiasDocumentalesErrorCatalog.RepositoryFailed);

                return TipologiasDocumentalesErrorResponseFactory.Build(
                    TipologiasDocumentalesErrorCatalog.RepositoryFailed,
                    effectiveRequestId,
                    "repository",
                    ex.Message,
                    new List<ResponseDropdownDto>());
            }
        }

        private Task<List<ResponseDropdownDto>> DispatchAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contexto,
            string defaultDbAlias,
            string requestId)
        {
            return contexto switch
            {
                ContextoProduccion => _repository.SolicitaPorProduccionExpedienteAsync(request.IdExpediente!.Value, defaultDbAlias, requestId),
                ContextoRadicacion => _repository.SolicitaPorRadicacionTramiteAsync(request.IdTipoTramite!.Value, IsEntrante(request.TipoPlantillaTramite), defaultDbAlias, requestId),
                ContextoWorkflow => _repository.SolicitaPorWorkflowTramiteAsync(request.IdTipoTramite!.Value, IsEntrante(request.TipoPlantillaTramite), defaultDbAlias, requestId),
                ContextoTrdSerie => _repository.SolicitaPorSerieAsync(request.IdSerie!.Value, defaultDbAlias, requestId),
                ContextoTrdSubSerie => _repository.SolicitaPorSubSerieAsync(request.IdSubSerie!.Value, defaultDbAlias, requestId),
                ContextoMigracion when request.IdSubSerie.HasValue && request.IdSubSerie.Value > 0 => _repository.SolicitaPorSubSerieAsync(request.IdSubSerie.Value, defaultDbAlias, requestId),
                ContextoMigracion => _repository.SolicitaPorSerieAsync(request.IdSerie!.Value, defaultDbAlias, requestId),
                _ => Task.FromResult(new List<ResponseDropdownDto>())
            };
        }

        private static string? ValidateRequiredParameters(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contexto)
        {
            return contexto switch
            {
                ContextoProduccion when !HasPositiveValue(request.IdExpediente) => "idExpediente",
                ContextoRadicacion when !HasPositiveValue(request.IdTipoTramite) => "idTipoTramite",
                ContextoWorkflow when !HasPositiveValue(request.IdTipoTramite) => "idTipoTramite",
                ContextoTrdSerie when !HasPositiveValue(request.IdSerie) => "idSerie",
                ContextoTrdSubSerie when !HasPositiveValue(request.IdSubSerie) => "idSubSerie",
                ContextoMigracion when !HasPositiveValue(request.IdSerie) && !HasPositiveValue(request.IdSubSerie) => "idSerie|idSubSerie",
                _ => null
            };
        }

        private static bool HasPositiveValue(long? value)
        {
            return value.HasValue && value.Value > 0;
        }

        private static bool IsEntrante(string? tipoPlantillaTramite)
        {
            var normalized = string.IsNullOrWhiteSpace(tipoPlantillaTramite)
                ? "RADICACION ENTRANTE"
                : tipoPlantillaTramite.Trim().ToUpperInvariant();

            return !normalized.Contains("SALIENTE", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeContext(string? contexto)
        {
            return string.IsNullOrWhiteSpace(contexto)
                ? string.Empty
                : contexto.Trim().ToUpperInvariant();
        }

        private static AppResponses<List<ResponseDropdownDto>> Validation(
            string code,
            string requestId,
            string field)
        {
            return TipologiasDocumentalesErrorResponseFactory.Build(
                code,
                requestId,
                field,
                null,
                new List<ResponseDropdownDto>());
        }
    }
}
