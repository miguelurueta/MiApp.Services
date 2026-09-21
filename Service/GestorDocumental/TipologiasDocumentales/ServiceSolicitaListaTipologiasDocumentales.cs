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
            int? usuarioId = null,
            string? defaultWorkflowDbAlias = null);
        Task<AppResponses<TipologiasDocumentalesResponseDto>> SolicitaListaTipologiasDocumentalesV2Async(
            SolicitaListaTipologiasDocumentalesRequest request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null,
            string? defaultWorkflowDbAlias = null);
    }

    public sealed class ServiceSolicitaListaTipologiasDocumentales : IServiceSolicitaListaTipologiasDocumentales
    {
        private readonly ITipologiasDocumentalesContextCoordinator _contextCoordinator;
        private readonly ILogger<ServiceSolicitaListaTipologiasDocumentales> _logger;

        public ServiceSolicitaListaTipologiasDocumentales(
            ITipologiasDocumentalesContextCoordinator contextCoordinator,
            ILogger<ServiceSolicitaListaTipologiasDocumentales> logger)
        {
            _contextCoordinator = contextCoordinator;
            _logger = logger;
        }

        public async Task<AppResponses<List<ResponseDropdownDto>>> SolicitaListaTipologiasDocumentalesAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null,
            string? defaultWorkflowDbAlias = null)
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

                if (!_contextCoordinator.Contiene(normalizedContext))
                {
                    return Validation(TipologiasDocumentalesErrorCatalog.ContextInvalid, effectiveRequestId, "contexto");
                }

                var strategy = _contextCoordinator.Obtener(normalizedContext);
                var parameterValidation = strategy.Validar(request!, version2: false);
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

                var requestContext = CreateRequestContext(defaultDbAlias, defaultWorkflowDbAlias, effectiveRequestId, usuarioId);
                var resolvedContext = await strategy.ResolverAsync(request!, requestContext);

                if (!resolvedContext.Resuelto)
                {
                    return Validation(resolvedContext.ErrorCode ?? TipologiasDocumentalesErrorCatalog.ContextNotResolved, effectiveRequestId, resolvedContext.ErrorField ?? "contexto");
                }

                _logger.LogInformation(
                    "tipologias.query.dispatch requestId={RequestId} usuarioId={UsuarioId} contextoSolicitado={ContextoSolicitado} contextoFinal={ContextoFinal} fuenteResolucion={FuenteResolucion} alias={Alias} stage={Stage}",
                    effectiveRequestId,
                    usuarioId,
                    resolvedContext.ContextoSolicitado,
                    resolvedContext.ContextoFinal,
                    resolvedContext.FuenteResolucion,
                    defaultDbAlias,
                    "service.repository");

                var rows = (await strategy.ConsultarAsync(request!, resolvedContext, requestContext, version2: false)).LegacyRows;

                // Todos los contextos devuelven tipo_doc_series.Id_Tipo_Doc_Series porque es el identificador canonico nuevo para carga documental; ID_TIPO_DOCUMENTAL_CHEQUEO solo pertenece a la lista legacy de chequeo y no forma parte del contrato publico.
                var data = rows
                    .Where(row => row.Id > 0)
                    .GroupBy(row => row.Id)
                    .Select(group => group.First())
                    .OrderBy(row => row.Descripcion, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                var metaStatus = data.Count == 0 ? "empty" : "success";
                _logger.LogInformation(
                    "tipologias.query.result requestId={RequestId} usuarioId={UsuarioId} contextoSolicitado={ContextoSolicitado} contextoFinal={ContextoFinal} fuenteResolucion={FuenteResolucion} alias={Alias} stage={Stage} durationMs={DurationMs} metaStatus={MetaStatus} rows={Rows}",
                    effectiveRequestId,
                    usuarioId,
                    resolvedContext.ContextoSolicitado,
                    resolvedContext.ContextoFinal,
                    resolvedContext.FuenteResolucion,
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

        public async Task<AppResponses<TipologiasDocumentalesResponseDto>> SolicitaListaTipologiasDocumentalesV2Async(
            SolicitaListaTipologiasDocumentalesRequest request,
            string defaultDbAlias,
            string requestId,
            int? usuarioId = null,
            string? defaultWorkflowDbAlias = null)
        {
            var sw = Stopwatch.StartNew();
            var effectiveRequestId = TipologiasDocumentalesErrorResponseFactory.EnsureRequestId(requestId);
            var empty = new TipologiasDocumentalesResponseDto();
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                    return TipologiasDocumentalesErrorResponseFactory.Build(TipologiasDocumentalesErrorCatalog.AliasRequired, effectiveRequestId, "defaulalias", data: empty);

                var normalizedContext = NormalizeContext(request?.Contexto);
                if (string.IsNullOrWhiteSpace(normalizedContext))
                    return TipologiasDocumentalesErrorResponseFactory.Build(TipologiasDocumentalesErrorCatalog.ContextRequired, effectiveRequestId, "contexto", data: empty);
                if (!_contextCoordinator.Contiene(normalizedContext))
                    return TipologiasDocumentalesErrorResponseFactory.Build(TipologiasDocumentalesErrorCatalog.ContextInvalid, effectiveRequestId, "contexto", data: empty);

                var strategy = _contextCoordinator.Obtener(normalizedContext);
                var invalidField = strategy.Validar(request!, version2: true);
                if (invalidField != null)
                    return TipologiasDocumentalesErrorResponseFactory.Build(TipologiasDocumentalesErrorCatalog.ParameterRequired, effectiveRequestId, invalidField, data: empty);

                var requestContext = CreateRequestContext(defaultDbAlias, defaultWorkflowDbAlias, effectiveRequestId, usuarioId);
                var resolved = await strategy.ResolverAsync(request!, requestContext);
                if (!resolved.Resuelto)
                    return TipologiasDocumentalesErrorResponseFactory.Build(resolved.ErrorCode ?? TipologiasDocumentalesErrorCatalog.ContextNotResolved, effectiveRequestId, resolved.ErrorField, data: empty);

                var queryResult = await strategy.ConsultarAsync(request!, resolved, requestContext, version2: true);
                var requiereTipologia = queryResult.RequiereTipologia;
                var fuente = queryResult.FuenteConfiguracion;
                var rows = queryResult.DetailRows.Count > 0
                    ? queryResult.DetailRows
                    : queryResult.LegacyRows.Select(x => new TipologiaDocumentalDto { Id = x.Id, Descripcion = x.Descripcion ?? string.Empty }).ToList();

                var tipologias = rows
                    .Where(x => x.Id > 0)
                    .GroupBy(x => x.Id)
                    .Select(g => new TipologiaDocumentalDto
                    {
                        Id = g.Key,
                        Descripcion = g.Select(x => x.Descripcion).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)) ?? string.Empty,
                        Obligatorio = g.Any(x => x.Obligatorio),
                        Unico = g.Any(x => x.Unico)
                    })
                    .OrderBy(x => x.Descripcion, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var data = new TipologiasDocumentalesResponseDto
                {
                    RequiereTipologia = requiereTipologia,
                    ContextoSolicitado = normalizedContext,
                    ContextoResuelto = resolved.ContextoFinal,
                    FuenteConfiguracion = fuente,
                    Tipologias = tipologias
                };
                _logger.LogInformation(
                    "tipologias.v2.result requestId={RequestId} usuarioId={UsuarioId} contextoSolicitado={ContextoSolicitado} contextoResuelto={ContextoResuelto} fuente={Fuente} idTipoTramite={IdTipoTramite} requiereTipologia={RequiereTipologia} rows={Rows} durationMs={DurationMs} metaStatus={MetaStatus}",
                    effectiveRequestId, usuarioId, normalizedContext, resolved.ContextoFinal, fuente, resolved.IdTipoTramite, requiereTipologia, tipologias.Count, sw.ElapsedMilliseconds, tipologias.Count == 0 ? "empty" : "success");
                return new AppResponses<TipologiasDocumentalesResponseDto>
                {
                    success = true,
                    message = tipologias.Count == 0 ? "Sin resultados" : "YES",
                    data = data,
                    meta = new AppMeta { Status = tipologias.Count == 0 ? "empty" : "success", RequestId = effectiveRequestId, Total = tipologias.Count },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "tipologias.v2.error requestId={RequestId} usuarioId={UsuarioId} contexto={Contexto} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode}", effectiveRequestId, usuarioId, request?.Contexto, "service.v2", sw.ElapsedMilliseconds, TipologiasDocumentalesErrorCatalog.RepositoryFailed);
                return TipologiasDocumentalesErrorResponseFactory.Build(TipologiasDocumentalesErrorCatalog.RepositoryFailed, effectiveRequestId, "repository", ex.Message, empty);
            }
        }

        private static TipologiasDocumentalesRequestContext CreateRequestContext(
            string defaultDbAlias,
            string? defaultWorkflowDbAlias,
            string requestId,
            int? usuarioId)
        {
            var alias = defaultDbAlias.Trim();
            return new TipologiasDocumentalesRequestContext(
                alias,
                string.IsNullOrWhiteSpace(defaultWorkflowDbAlias) ? alias : defaultWorkflowDbAlias.Trim(),
                requestId,
                usuarioId);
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
