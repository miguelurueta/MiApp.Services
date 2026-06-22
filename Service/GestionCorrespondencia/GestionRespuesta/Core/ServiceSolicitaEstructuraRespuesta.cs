using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.Core;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core;
using MiApp.Services.Service.Workflow.RutaTrabajo;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core
{
    public interface IServiceSolicitaEstructuraRespuesta
    {
        Task<AppResponses<List<RaRespuestaRadicado>>> SolicitaEstructuraRespuestaIdTareaAsync(long idTareaWf, string defaultDbAlias);
    }

    public sealed class ServiceSolicitaEstructuraRespuesta : IServiceSolicitaEstructuraRespuesta
    {
        private readonly ISolicitaEstructuraRespuestaIdTareaRepository _repository;
        private readonly ISolicitaGabineteRadicadoWorkflowService _workflowService;
        private readonly ILogger<ServiceSolicitaEstructuraRespuesta> _logger;

        public ServiceSolicitaEstructuraRespuesta(
            ISolicitaEstructuraRespuestaIdTareaRepository repository,
            ISolicitaGabineteRadicadoWorkflowService workflowService,
            ILogger<ServiceSolicitaEstructuraRespuesta> logger)
        {
            _repository = repository;
            _workflowService = workflowService;
            _logger = logger;
        }

        public async Task<AppResponses<List<RaRespuestaRadicado>>> SolicitaEstructuraRespuestaIdTareaAsync(long idTareaWf, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                var alias = defaultDbAlias.Trim();
                var primary = await _repository.SolicitaEstructuraRespuestaIdTareaAsync(idTareaWf, alias);
                if (!primary.success)
                {
                    return new AppResponses<List<RaRespuestaRadicado>>
                    {
                        success = false,
                        message = primary.message,
                        data = [],
                        meta = primary.meta,
                        errors = primary.errors
                    };
                }

                if (primary.data != null && primary.data.Count > 0)
                {
                    return NormalizeSuccess(primary);
                }

                _logger.LogInformation(
                    "SolicitaEstructuraRespuestaIdTarea fallback: idTareaWf={IdTareaWf} alias={Alias} estado=primary_empty",
                    idTareaWf,
                    alias);

                var workflowResult = await _workflowService.SolicitaPorIdTareaWorkflowAsync(idTareaWf, alias, alias);
                var radicado = workflowResult.data?.Radicado?.Trim();
                var existeRadicado = workflowResult.success
                    && workflowResult.data != null
                    && string.Equals(workflowResult.data.EstadoExistenciaRadicado, "YES", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(radicado);

                if (!existeRadicado)
                {
                    _logger.LogWarning(
                        "SolicitaEstructuraRespuestaIdTarea fallback: idTareaWf={IdTareaWf} alias={Alias} estado=no_radicado",
                        idTareaWf,
                        alias);
                    return NormalizeSuccess(primary);
                }

                var syncResult = await _repository.ActualizaIdTareaWfPorRadicadoAsync(idTareaWf, radicado!, alias);
                if (!syncResult.Success)
                {
                    _logger.LogError(
                        "SolicitaEstructuraRespuestaIdTarea sync: idTareaWf={IdTareaWf} alias={Alias} radicado={Radicado} error={Error}",
                        idTareaWf,
                        alias,
                        radicado,
                        syncResult.ErrorMessage);
                    return NormalizeSuccess(primary);
                }

                if (syncResult.RowsAffected <= 0)
                {
                    _logger.LogWarning(
                        "SolicitaEstructuraRespuestaIdTarea sync: idTareaWf={IdTareaWf} alias={Alias} radicado={Radicado} rowsAffected=0",
                        idTareaWf,
                        alias,
                        radicado);
                    return NormalizeSuccess(primary);
                }

                var requiry = await _repository.SolicitaEstructuraRespuestaIdTareaAsync(idTareaWf, alias);
                if (!requiry.success)
                {
                    return new AppResponses<List<RaRespuestaRadicado>>
                    {
                        success = false,
                        message = requiry.message,
                        data = [],
                        meta = requiry.meta,
                        errors = requiry.errors
                    };
                }

                _logger.LogInformation(
                    "SolicitaEstructuraRespuestaIdTarea sync: idTareaWf={IdTareaWf} alias={Alias} radicado={Radicado} rowsAffected={RowsAffected} estado=requery",
                    idTareaWf,
                    alias,
                    radicado,
                    syncResult.RowsAffected);

                return NormalizeSuccess(requiry);
            }
            catch (Exception ex)
            {
                return new AppResponses<List<RaRespuestaRadicado>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaEstructuraRespuestaIdTarea",
                    data = [],
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "defaultDbAlias",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<List<RaRespuestaRadicado>> NormalizeSuccess(AppResponses<List<RaRespuestaRadicado>> source)
        {
            var rows = source.data ?? [];
            var meta = source.meta ?? new AppMeta();
            meta.Status ??= rows.Count > 0 ? "success" : "empty";

            return new AppResponses<List<RaRespuestaRadicado>>
            {
                success = true,
                message = rows.Count > 0 ? (string.IsNullOrWhiteSpace(source.message) ? "YES" : source.message) : "Sin resultados",
                data = rows,
                meta = meta,
                errors = []
            };
        }

        private static AppResponses<List<RaRespuestaRadicado>> Validation(string field, string message)
        {
            return new AppResponses<List<RaRespuestaRadicado>>
            {
                success = false,
                message = message,
                data = [],
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}
