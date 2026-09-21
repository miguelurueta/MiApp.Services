using System.Diagnostics;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales
{
    public interface IContextoTipologiaResolverService
    {
        Task<ContextoTipologiaResuelto> ResolverAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contextoNormalizado,
            string defaultDbAlias,
            string defaultWorkflowDbAlias,
            string requestId,
            int? usuarioId = null);
    }

    public sealed class ContextoTipologiaResolverService : IContextoTipologiaResolverService
    {
        private const string ContextoProduccion = "PRODUCCION";
        private const string ContextoRadicacion = "RADICACION";
        private const string ContextoWorkflow = "WORKFLOW";
        private const string ContextoGestionRespuesta = "GESTION_RESPUESTA";
        private const string ContextoTrdSerie = "TRD_SERIE";
        private const string ContextoTrdSubSerie = "TRD_SUBSERIE";
        private const string ContextoMigracion = "MIGRACION";

        private readonly IContextoTipologiaResolverRepository _repository;
        private readonly ILogger<ContextoTipologiaResolverService> _logger;

        public ContextoTipologiaResolverService(
            IContextoTipologiaResolverRepository repository,
            ILogger<ContextoTipologiaResolverService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<ContextoTipologiaResuelto> ResolverAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contextoNormalizado,
            string defaultDbAlias,
            string defaultWorkflowDbAlias,
            string requestId,
            int? usuarioId = null)
        {
            var sw = Stopwatch.StartNew();
            _logger.LogInformation(
                "tipologias.context.resolve.start requestId={RequestId} usuarioId={UsuarioId} alias={Alias} contextoSolicitado={ContextoSolicitado} idTareaWf={IdTareaWf} idRutaWf={IdRutaWf} nombreRutaWorkflow={NombreRutaWorkflow} idTipoTramite={IdTipoTramite} idExpediente={IdExpediente} radicadoExterno={RadicadoExterno} matriculaPresente={MatriculaPresente}",
                requestId,
                usuarioId,
                defaultDbAlias,
                contextoNormalizado,
                request.IdTareaWf,
                request.IdRutaWf,
                request.NombreRutaWorkflow,
                request.IdTipoTramite,
                request.IdExpediente,
                request.RadicadoExterno,
                !string.IsNullOrWhiteSpace(request.Matricula));

            if (HasPositiveValue(request.IdTipoTramite) && IsTramiteContext(contextoNormalizado))
            {
                return Resolved(
                    request,
                    contextoNormalizado,
                    contextoNormalizado,
                    "explicit-idTipoTramite",
                    idTipoTramite: request.IdTipoTramite,
                    durationMs: sw.ElapsedMilliseconds);
            }

            if (CanResolveWorkflow(request, contextoNormalizado))
            {
                var workflowResolution = await TryResolveWorkflowAsync(request, contextoNormalizado, defaultDbAlias, defaultWorkflowDbAlias, requestId, sw);
                if (workflowResolution.Resuelto)
                {
                    return workflowResolution;
                }

                if (!string.IsNullOrWhiteSpace(workflowResolution.ErrorCode))
                {
                    return workflowResolution;
                }
            }

            if (!string.IsNullOrWhiteSpace(request.RadicadoExterno))
            {
                var idExpediente = await _repository.SolicitaIdExpedientePorRadicadoExternoAsync(
                    request.RadicadoExterno,
                    defaultDbAlias,
                    requestId);

                if (HasPositiveValue(idExpediente))
                {
                    _logger.LogInformation(
                        "tipologias.context.resolve.external.expediente requestId={RequestId} contextoFinal={ContextoFinal} fuenteResolucion={FuenteResolucion} idExpediente={IdExpediente} durationMs={DurationMs}",
                        requestId,
                        ContextoProduccion,
                        "radicado-externo-expediente",
                        idExpediente,
                        sw.ElapsedMilliseconds);

                    return Resolved(request, contextoNormalizado, ContextoProduccion, "radicado-externo-expediente", idExpediente: idExpediente, durationMs: sw.ElapsedMilliseconds);
                }
            }

            if (!string.IsNullOrWhiteSpace(request.Matricula) && !string.IsNullOrWhiteSpace(request.NombreGabinete))
            {
                var idExpediente = await _repository.SolicitaIdExpedienteSiiAsync(
                    request.Matricula,
                    request.NombreGabinete,
                    defaultDbAlias,
                    requestId);

                if (HasPositiveValue(idExpediente))
                {
                    _logger.LogInformation(
                        "tipologias.context.resolve.sii.cache requestId={RequestId} contextoFinal={ContextoFinal} fuenteResolucion={FuenteResolucion} idExpediente={IdExpediente} durationMs={DurationMs}",
                        requestId,
                        ContextoProduccion,
                        "sii-cache-expediente",
                        idExpediente,
                        sw.ElapsedMilliseconds);

                    return Resolved(request, contextoNormalizado, ContextoProduccion, "sii-cache-expediente", idExpediente: idExpediente, durationMs: sw.ElapsedMilliseconds);
                }
            }

            if (HasPositiveValue(request.IdExpediente) && string.Equals(contextoNormalizado, ContextoProduccion, StringComparison.OrdinalIgnoreCase))
            {
                return Resolved(request, contextoNormalizado, ContextoProduccion, "explicit-idExpediente", idExpediente: request.IdExpediente, durationMs: sw.ElapsedMilliseconds);
            }

            if (HasPositiveValue(request.IdSerie) && (string.Equals(contextoNormalizado, ContextoTrdSerie, StringComparison.OrdinalIgnoreCase) || string.Equals(contextoNormalizado, ContextoMigracion, StringComparison.OrdinalIgnoreCase)))
            {
                return Resolved(request, contextoNormalizado, contextoNormalizado, "explicit-trd-serie", idSerie: request.IdSerie, durationMs: sw.ElapsedMilliseconds);
            }

            if (HasPositiveValue(request.IdSubSerie) && (string.Equals(contextoNormalizado, ContextoTrdSubSerie, StringComparison.OrdinalIgnoreCase) || string.Equals(contextoNormalizado, ContextoMigracion, StringComparison.OrdinalIgnoreCase)))
            {
                return Resolved(request, contextoNormalizado, contextoNormalizado, "explicit-trd-subserie", idSubSerie: request.IdSubSerie, durationMs: sw.ElapsedMilliseconds);
            }

            _logger.LogWarning(
                "tipologias.context.resolve.not_found requestId={RequestId} usuarioId={UsuarioId} alias={Alias} contextoSolicitado={ContextoSolicitado} durationMs={DurationMs} errorCode={ErrorCode}",
                requestId,
                usuarioId,
                defaultDbAlias,
                contextoNormalizado,
                sw.ElapsedMilliseconds,
                TipologiasDocumentalesErrorCatalog.ContextNotResolved);

            return ContextoTipologiaResuelto.NoResuelto(contextoNormalizado);
        }

        private async Task<ContextoTipologiaResuelto> TryResolveWorkflowAsync(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contextoNormalizado,
            string defaultDbAlias,
            string defaultWorkflowDbAlias,
            string requestId,
            Stopwatch sw)
        {
            _logger.LogInformation(
                "tipologias.context.resolve.workflow.route_from_task.start requestId={RequestId} contexto={Contexto} workflowAlias={WorkflowAlias} idTareaWf={IdTareaWf} idRutaWfRequest={IdRutaWfRequest}",
                requestId,
                contextoNormalizado,
                defaultWorkflowDbAlias,
                request.IdTareaWf,
                request.IdRutaWf);

            // IdRutaWf is optional for public consumers. The workflow task is the source of truth, so the route is resolved from INICIO_TAREAS_WORKFLOW when the request omits it or sends zero.
            var idRutaWfResolved = await _repository.SolicitaIdRutaWorkflowPorTareaAsync(
                request.IdTareaWf!.Value,
                defaultWorkflowDbAlias,
                requestId);

            if (!HasPositiveValue(idRutaWfResolved))
            {
                _logger.LogWarning(
                    "tipologias.context.resolve.workflow.route_from_task.result requestId={RequestId} contexto={Contexto} workflowAlias={WorkflowAlias} idTareaWf={IdTareaWf} idRutaWfRequest={IdRutaWfRequest} idRutaWfResolved={IdRutaWfResolved} found={Found} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    requestId,
                    contextoNormalizado,
                    defaultWorkflowDbAlias,
                    request.IdTareaWf,
                    request.IdRutaWf,
                    idRutaWfResolved,
                    false,
                    sw.ElapsedMilliseconds,
                    TipologiasDocumentalesErrorCatalog.WorkflowRouteNotResolved,
                    "error");

                return new ContextoTipologiaResuelto
                {
                    Resuelto = false,
                    ContextoSolicitado = contextoNormalizado,
                    ContextoFinal = string.Empty,
                    FuenteResolucion = "workflow-route-not-resolved",
                    ErrorCode = TipologiasDocumentalesErrorCatalog.WorkflowRouteNotResolved,
                    ErrorField = "idTareaWf"
                };
            }

            if (request.IdRutaWf.HasValue && request.IdRutaWf.Value > 0 && request.IdRutaWf.Value != idRutaWfResolved.Value)
            {
                // A route sent by the client is treated as a hint only. It must match the route stored for the workflow task.
                _logger.LogWarning(
                    "tipologias.context.resolve.workflow.route_mismatch requestId={RequestId} contexto={Contexto} workflowAlias={WorkflowAlias} idTareaWf={IdTareaWf} idRutaWfRequest={IdRutaWfRequest} idRutaWfResolved={IdRutaWfResolved} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    requestId,
                    contextoNormalizado,
                    defaultWorkflowDbAlias,
                    request.IdTareaWf,
                    request.IdRutaWf,
                    idRutaWfResolved,
                    sw.ElapsedMilliseconds,
                    TipologiasDocumentalesErrorCatalog.WorkflowRouteMismatch,
                    "error");

                return new ContextoTipologiaResuelto
                {
                    Resuelto = false,
                    ContextoSolicitado = contextoNormalizado,
                    ContextoFinal = string.Empty,
                    FuenteResolucion = "workflow-route-mismatch",
                    ErrorCode = TipologiasDocumentalesErrorCatalog.WorkflowRouteMismatch,
                    ErrorField = "idRutaWf"
                };
            }

            var idRutaWf = idRutaWfResolved.Value;

            _logger.LogInformation(
                "tipologias.context.resolve.workflow.route_from_task.result requestId={RequestId} contexto={Contexto} workflowAlias={WorkflowAlias} idTareaWf={IdTareaWf} idRutaWfRequest={IdRutaWfRequest} idRutaWfResolved={IdRutaWfResolved} found={Found} durationMs={DurationMs}",
                requestId,
                contextoNormalizado,
                defaultWorkflowDbAlias,
                request.IdTareaWf,
                request.IdRutaWf,
                idRutaWf,
                true,
                sw.ElapsedMilliseconds);

            var nombreCampo = await _repository.SolicitaNombreCampoTramiteRutaAsync(
                idRutaWf,
                defaultWorkflowDbAlias,
                requestId);

            if (string.IsNullOrWhiteSpace(nombreCampo))
            {
                return ContextoTipologiaResuelto.NoResuelto(contextoNormalizado);
            }

            var nombreRutaWorkflow = await _repository.SolicitaNombreRutaWorkflowAsync(
                idRutaWf,
                defaultWorkflowDbAlias,
                requestId);

            if (string.IsNullOrWhiteSpace(nombreRutaWorkflow))
            {
                return ContextoTipologiaResuelto.NoResuelto(contextoNormalizado);
            }

            var nombreTramite = await _repository.SolicitaNombreTramiteWorkflowAsync(
                request.IdTareaWf!.Value,
                nombreRutaWorkflow,
                nombreCampo,
                defaultWorkflowDbAlias,
                requestId);

            if (string.IsNullOrWhiteSpace(nombreTramite))
            {
                return ContextoTipologiaResuelto.NoResuelto(contextoNormalizado);
            }

            var idTipoTramite = await _repository.SolicitaIdTipoTramitePorDescripcionAsync(nombreTramite, defaultDbAlias, requestId);
            var fuenteResolucion = "workflow-dat-adic-tar";
            if (!HasPositiveValue(idTipoTramite))
            {
                idTipoTramite = await _repository.SolicitaIdTipoTramiteExternoPorNombreAsync(nombreTramite, defaultDbAlias, requestId);
                fuenteResolucion = "workflow-external-tramite";
            }

            if (!HasPositiveValue(idTipoTramite))
            {
                return ContextoTipologiaResuelto.NoResuelto(contextoNormalizado);
            }

            _logger.LogInformation(
                "tipologias.context.resolve.external.tramite requestId={RequestId} contextoFinal={ContextoFinal} fuenteResolucion={FuenteResolucion} idTipoTramite={IdTipoTramite} durationMs={DurationMs}",
                requestId,
                contextoNormalizado,
                fuenteResolucion,
                idTipoTramite,
                sw.ElapsedMilliseconds);

            return Resolved(
                request,
                contextoNormalizado,
                contextoNormalizado,
                fuenteResolucion,
                idTipoTramite: idTipoTramite,
                idRutaWf: idRutaWf,
                nombreTramite: nombreTramite,
                durationMs: sw.ElapsedMilliseconds);
        }

        private static bool CanResolveWorkflow(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contextoNormalizado)
        {
            return HasPositiveValue(request.IdTareaWf)
                && (string.Equals(contextoNormalizado, ContextoWorkflow, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(contextoNormalizado, ContextoGestionRespuesta, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsTramiteContext(string contexto)
        {
            return string.Equals(contexto, ContextoRadicacion, StringComparison.OrdinalIgnoreCase)
                || string.Equals(contexto, ContextoWorkflow, StringComparison.OrdinalIgnoreCase)
                || string.Equals(contexto, ContextoGestionRespuesta, StringComparison.OrdinalIgnoreCase);
        }

        private static ContextoTipologiaResuelto Resolved(
            SolicitaListaTipologiasDocumentalesRequest request,
            string contextoSolicitado,
            string contextoFinal,
            string fuenteResolucion,
            long? idTipoTramite = null,
            long? idExpediente = null,
            long? idSerie = null,
            long? idSubSerie = null,
            int? idRutaWf = null,
            string? nombreTramite = null,
            long durationMs = 0)
        {
            return new ContextoTipologiaResuelto
            {
                Resuelto = true,
                ContextoSolicitado = contextoSolicitado,
                ContextoFinal = contextoFinal,
                IdTipoTramite = idTipoTramite ?? request.IdTipoTramite,
                IdExpediente = idExpediente ?? request.IdExpediente,
                IdSerie = idSerie ?? request.IdSerie,
                IdSubSerie = idSubSerie ?? request.IdSubSerie,
                IdRutaWf = idRutaWf ?? request.IdRutaWf,
                NombreTramite = nombreTramite,
                FuenteResolucion = fuenteResolucion,
                DurationMs = durationMs
            };
        }

        private static bool HasPositiveValue(long? value)
        {
            return value.HasValue && value.Value > 0;
        }

        private static bool HasPositiveValue(int? value)
        {
            return value.HasValue && value.Value > 0;
        }
    }

    public sealed class ContextoTipologiaResuelto
    {
        public bool Resuelto { get; init; }
        public string ContextoSolicitado { get; init; } = string.Empty;
        public string ContextoFinal { get; init; } = string.Empty;
        public long? IdTipoTramite { get; init; }
        public long? IdExpediente { get; init; }
        public long? IdSerie { get; init; }
        public long? IdSubSerie { get; init; }
        public int? IdRutaWf { get; init; }
        public string? NombreTramite { get; init; }
        public string FuenteResolucion { get; init; } = string.Empty;
        public long DurationMs { get; init; }
        public string? ErrorCode { get; init; }
        public string? ErrorField { get; init; }

        public static ContextoTipologiaResuelto NoResuelto(
            string contextoSolicitado,
            string? errorCode = null,
            string? errorField = null)
        {
            return new ContextoTipologiaResuelto
            {
                Resuelto = false,
                ContextoSolicitado = contextoSolicitado,
                ContextoFinal = string.Empty,
                FuenteResolucion = "not-resolved",
                ErrorCode = errorCode,
                ErrorField = errorField
            };
        }
    }
}
