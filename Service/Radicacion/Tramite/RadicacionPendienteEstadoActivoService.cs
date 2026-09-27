using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.Tramite;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Workflow.RutaTrabajo;
using Microsoft.Extensions.Logging;
using System.Diagnostics;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRadicacionPendienteEstadoActivoService
    {
        Task<AppResponses<RadicacionPendienteEstadoActivoDto>> SolicitaEstadoActivo(
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null,
            string? workflowDbAlias = null);
    }

    public sealed class RadicacionPendienteEstadoActivoService : IRadicacionPendienteEstadoActivoService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly IRadicacionPendienteEstadoActivoRepository _estadoActivoRepository;
        private readonly IWorkflowRouteLookupService _workflowRouteLookupService;
        private readonly ILogger<RadicacionPendienteEstadoActivoService>? _logger;

        public RadicacionPendienteEstadoActivoService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            IRadicacionPendienteEstadoActivoRepository estadoActivoRepository,
            IWorkflowRouteLookupService workflowRouteLookupService,
            ILogger<RadicacionPendienteEstadoActivoService>? logger = null)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _estadoActivoRepository = estadoActivoRepository;
            _workflowRouteLookupService = workflowRouteLookupService;
            _logger = logger;
        }

        public async Task<AppResponses<RadicacionPendienteEstadoActivoDto>> SolicitaEstadoActivo(
            int idUsuarioGestion,
            string defaultDbAlias,
            string? requestId = null,
            string? workflowDbAlias = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            var stopwatch = Stopwatch.StartNew();
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido", requestId);
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Validation(
                        "usuarioGestion",
                        "No fue posible resolver el usuario radicador relacionado.",
                        requestId);
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation(
                        "usuarioGestion.data.Relacion_Id_Usuario_Radicacion",
                        "El usuario radicador relacionado al usuario de gestion es null o 0.",
                        requestId);
                }

                var plantilla = await _plantillaRepository
                    .SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);
                if (!plantilla.success || plantilla.data == null)
                {
                    return Validation(
                        "plantilla",
                        "No fue posible resolver la plantilla default de radicacion.",
                        requestId);
                }

                var activo = await _estadoActivoRepository.SolicitaEstadoActivo(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion,
                    defaultDbAlias);
                if (!activo.success)
                {
                    LogOutcome(
                        requestId,
                        idUsuarioGestion,
                        stopwatch.ElapsedMilliseconds,
                        "RADICACION_ACTIVO_REPOSITORY_ERROR",
                        "error");
                    return Failure(
                        "RADICACION_ACTIVO_REPOSITORY_ERROR",
                        "Error al consultar estado activo de radicacion",
                        "No fue posible consultar el tramite activo de radicacion.",
                        requestId,
                        activo.errors);
                }

                var row = activo.data?.FirstOrDefault();
                if (row == null)
                {
                    LogOutcome(requestId, idUsuarioGestion, stopwatch.ElapsedMilliseconds, null, "ok");
                    return Success(NoActivo(), requestId, "ok");
                }

                var metaStatus = row.total_activos > 1 ? "multiple-active-warning" : "ok";
                string? errorCode = null;
                int? effectiveRoute = null;

                if (row.id_tarea_workflow.GetValueOrDefault() > 0)
                {
                    if (string.IsNullOrWhiteSpace(workflowDbAlias))
                    {
                        metaStatus = "workflow-alias-unavailable";
                        errorCode = "RADICACION_ACTIVO_WORKFLOW_ALIAS_UNAVAILABLE";
                    }
                    else
                    {
                        try
                        {
                            effectiveRoute = await _workflowRouteLookupService.ResolveByTaskAsync(
                                row.id_tarea_workflow.Value,
                                workflowDbAlias,
                                requestId);
                            if (!effectiveRoute.HasValue)
                            {
                                metaStatus = "workflow-route-unresolved";
                                errorCode = "RADICACION_ACTIVO_WORKFLOW_ROUTE_UNRESOLVED";
                            }
                        }
                        catch
                        {
                            metaStatus = "workflow-route-unresolved";
                            errorCode = "RADICACION_ACTIVO_WORKFLOW_ROUTE_UNRESOLVED";
                        }
                    }
                }

                LogOutcome(requestId, idUsuarioGestion, stopwatch.ElapsedMilliseconds, errorCode, metaStatus);
                return Success(Map(row, effectiveRoute), requestId, metaStatus);
            }
            catch
            {
                LogOutcome(
                    requestId,
                    idUsuarioGestion,
                    stopwatch.ElapsedMilliseconds,
                    "RADICACION_ACTIVO_UNEXPECTED",
                    "error");
                return Failure(
                    "RADICACION_ACTIVO_UNEXPECTED",
                    "Error inesperado al consultar estado activo de radicacion",
                    "No fue posible consultar si existe un tramite activo de radicacion.",
                    requestId);
            }
        }

        private void LogOutcome(
            string requestId,
            int usuarioId,
            long durationMs,
            string? errorCode,
            string metaStatus)
        {
            _logger?.LogInformation(
                "radicacion_estado_activo requestId={RequestId} usuarioId={UsuarioId} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                requestId,
                usuarioId,
                durationMs,
                errorCode,
                metaStatus);
        }

        private static RadicacionPendienteEstadoActivoDto Map(RadicacionPendienteEstadoActivoRow row, int? effectiveRoute)
        {
            var tieneActivo = row.estado == 0;
            var requiereGestionDocumental = tieneActivo && row.id_estado_radicado > 0;
            return new RadicacionPendienteEstadoActivoDto
            {
                TieneActivoEstado0 = tieneActivo,
                IdEstadoRadicado = row.id_estado_radicado,
                IdRadicado = row.id_radicado,
                ConsecutivoRadicado = row.consecutivo_radicado,
                IdTareaWorkflow = row.id_tarea_workflow,
                IdRutaWorkflow = effectiveRoute,
                EstadoActual = row.estado,
                Tramite = row.tramite,
                Remitente = row.remitente,
                PlantillaId = row.system_plantilla_radicado_id_Plantilla,
                TipoPlantillaId = row.tipo_plantilla_radicado,
                RequiereGestionDocumental = requiereGestionDocumental,
                TieneTramiteDocumentalActivoEstado0 = requiereGestionDocumental,
                DestinoPostRegistro = requiereGestionDocumental ? "documentos" : "resumen",
                ContextoDocumental = new RadicacionPendienteContextoDocumentalDto
                {
                    IdGabinete = row.id_gabinete,
                    NombreGabinete = row.nombre_gabinete,
                    IdTipoTramite = row.id_tipo_tramite,
                    TipoPlantillaTramite = MapTipoPlantillaTramite(row.tipo_plantilla_radicado),
                    NombreTramite = row.nombre_tramite,
                    UtilEstadoPendienteRad = row.util_estado_pendiente_rad == 1,
                    IdRutaWorkflow = effectiveRoute,
                    IdRutaWorkflowConfigurada = row.id_ruta_workflow_configurada
                }
            };
        }

        private static string? MapTipoPlantillaTramite(int? tipoPlantillaRadicado)
        {
            return tipoPlantillaRadicado switch
            {
                1 => "RADICACION ENTRANTE",
                2 => "RADICACION SALIENTE",
                _ => null
            };
        }

        private static RadicacionPendienteEstadoActivoDto NoActivo() => new()
        {
            TieneActivoEstado0 = false,
            EstadoActual = null,
            RequiereGestionDocumental = false,
            TieneTramiteDocumentalActivoEstado0 = false,
            DestinoPostRegistro = "resumen",
            ContextoDocumental = null
        };

        private static AppResponses<RadicacionPendienteEstadoActivoDto> Success(
            RadicacionPendienteEstadoActivoDto data,
            string requestId,
            string metaStatus)
        {
            return new AppResponses<RadicacionPendienteEstadoActivoDto>
            {
                success = true,
                message = "OK",
                data = data,
                errors = [],
                meta = new AppMeta
                {
                    Status = metaStatus,
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        private static AppResponses<RadicacionPendienteEstadoActivoDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure(
                "RADICACION_ACTIVO_VALIDATION",
                message,
                message,
                requestId,
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation",
                        Code = "RADICACION_ACTIVO_VALIDATION",
                        UserMessage = message
                    }
                ]);
        }

        private static AppResponses<RadicacionPendienteEstadoActivoDto> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            object[]? errors = null)
        {
            return new AppResponses<RadicacionPendienteEstadoActivoDto>
            {
                success = false,
                message = $"{message}. Code={code}; requestId={requestId}",
                data = null!,
                errors = errors == null || errors.Length == 0
                    ?
                    [
                        new AppError
                        {
                            Type = "Error",
                            Code = code,
                            Message = message,
                            UserMessage = userMessage
                        }
                    ]
                    : NormalizeErrors(errors, code, userMessage),
                meta = new AppMeta
                {
                    Status = "ERROR",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        private static object[] NormalizeErrors(object[] errors, string code, string userMessage)
        {
            return errors
                .Select(error => error is AppError appError
                    ? new AppError
                    {
                        Type = string.IsNullOrWhiteSpace(appError.Type) ? "Error" : appError.Type,
                        Code = string.IsNullOrWhiteSpace(appError.Code) ? code : appError.Code,
                        Message = Sanitize(appError.Message),
                        UserMessage = string.IsNullOrWhiteSpace(appError.UserMessage) ? userMessage : appError.UserMessage,
                        Field = appError.Field
                    }
                    : new AppError
                    {
                        Type = "Error",
                        Code = code,
                        Message = "Error sanitizado",
                        UserMessage = userMessage
                    })
                .Cast<object>()
                .ToArray();
        }

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Error sanitizado";
            }

            var sanitized = value.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("password", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains(" at ", StringComparison.OrdinalIgnoreCase))
            {
                return "Error sanitizado";
            }

            return sanitized;
        }
    }
}
