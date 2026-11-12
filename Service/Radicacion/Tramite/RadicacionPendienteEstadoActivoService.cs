using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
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
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.Tramite.Errors;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRadicacionPendienteEstadoActivoService
    {
        /// <summary>Recupera el estado activo del actor y la plantilla backend, resolviendo contexto documental y ruta efectiva sin suplir configuración ausente.</summary>
        /// <param name="idUsuarioGestion">Actor de Gestión autenticado cuya relación determina el radicador autorizado.</param>
        /// <param name="defaultDbAlias">Alias DA autenticado.</param>
        /// <param name="requestId">Correlación HTTP existente; se genera cuando está ausente.</param>
        /// <param name="workflowDbAlias">Alias Workflow para resolver la ruta de una tarea existente, cuando está disponible.</param>
        /// <returns>Activo con contexto concreto, éxito sin activo o fallo compatible con diagnóstico seguro.</returns>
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

        /// <summary>Recupera el estado activo del actor y la plantilla backend, resolviendo contexto documental y ruta efectiva sin suplir configuración ausente.</summary>
        /// <param name="idUsuarioGestion">Actor de Gestión autenticado cuya relación determina el radicador autorizado.</param>
        /// <param name="defaultDbAlias">Alias DA autenticado.</param>
        /// <param name="requestId">Correlación HTTP existente; se genera cuando está ausente.</param>
        /// <param name="workflowDbAlias">Alias Workflow para resolver la ruta de una tarea existente, cuando está disponible.</param>
        /// <returns>Activo con contexto concreto, éxito sin activo o fallo compatible con diagnóstico seguro.</returns>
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
                return CrearValidacionEstadoActivo("idUsuarioGestion", "IdUsuarioGestion requerido", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return CrearValidacionEstadoActivo("defaultDbAlias", "DefaultDbAlias requerido", requestId);
            }

            try
            {
                var usuarioGestion = await TomarDatabaseCall.Run(diagnostico => _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias, diagnostico));
                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return CrearValidacionEstadoActivo(
                        "usuarioGestion",
                        "No fue posible resolver el usuario radicador relacionado.",
                        requestId);
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return CrearValidacionEstadoActivo(
                        "usuarioGestion.data.Relacion_Id_Usuario_Radicacion",
                        "El usuario radicador relacionado al usuario de gestion es null o 0.",
                        requestId);
                }
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);
                if (!plantilla.success || plantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<RadicacionPendienteEstadoActivoDto>(
                        plantilla, requestId, "RADICACION_ACTIVO_VALIDATION",
                        "No fue posible resolver la plantilla default de radicacion.", campo: "plantilla");
                }

                var diagnosticoEstado = new DatabaseOperationDiagnostics();
                var activo = _estadoActivoRepository is IRadicacionPendienteEstadoActivoConDiagnostico lector
                    ? await lector.ConsultarEstadoActivoConDiagnosticoAsync(
                        plantilla.data.id_Plantilla, idUsuarioRadicacion, defaultDbAlias, diagnosticoEstado)
                    : await _estadoActivoRepository.SolicitaEstadoActivo(
                        plantilla.data.id_Plantilla, idUsuarioRadicacion, defaultDbAlias);
                if (!activo.success)
                {
                    RegistrarResultadoEstadoActivo(
                        requestId,
                        idUsuarioGestion,
                        stopwatch.ElapsedMilliseconds,
                        "RADICACION_ACTIVO_REPOSITORY_ERROR",
                        "error");
                    return AgregarDiagnosticoEstadoActivo(CrearFalloEstadoActivo(
                        "RADICACION_ACTIVO_REPOSITORY_ERROR",
                        "Error al consultar estado activo de radicacion",
                        "No fue posible consultar el tramite activo de radicacion.",
                        requestId,
                        activo.errors), diagnosticoEstado);
                }

                var row = activo.data?.FirstOrDefault();
                if (row == null)
                {
                    RegistrarResultadoEstadoActivo(requestId, idUsuarioGestion, stopwatch.ElapsedMilliseconds, null, "ok");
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

                RegistrarResultadoEstadoActivo(requestId, idUsuarioGestion, stopwatch.ElapsedMilliseconds, errorCode, metaStatus);
                return Success(MapearEstadoActivoDocumental(row, effectiveRoute), requestId, metaStatus);
            }
            catch (DatabaseOperationDiagnosticException fallo)
            {
                RegistrarResultadoEstadoActivo(requestId, idUsuarioGestion, stopwatch.ElapsedMilliseconds, "RADICACION_ACTIVO_REPOSITORY_ERROR", "error");
                return AgregarDiagnosticoEstadoActivo(CrearFalloEstadoActivo("RADICACION_ACTIVO_REPOSITORY_ERROR",
                    "Error al consultar estado activo de radicacion", "No fue posible consultar el tramite activo de radicacion.",
                    requestId), fallo.Diagnostic);
            }
            catch (Exception fallo)
            {
                RegistrarResultadoEstadoActivo(
                    requestId,
                    idUsuarioGestion,
                    stopwatch.ElapsedMilliseconds,
                    "RADICACION_ACTIVO_UNEXPECTED",
                    "error");
                var diagnostico = new DatabaseOperationDiagnostics();
                diagnostico.Capture("read-active-state", fallo);
                return AgregarDiagnosticoEstadoActivo(CrearFalloEstadoActivo(
                    "RADICACION_ACTIVO_UNEXPECTED",
                    "Error inesperado al consultar estado activo de radicacion",
                    "No fue posible consultar si existe un tramite activo de radicacion.",
                    requestId), diagnostico);
            }
        }

        /// <summary>Registra el resultado seguro de la lectura con correlación y duración, sin causa cruda ni datos documentales.</summary>
        /// <param name="requestId">Identificador correlacionado de solicitud.</param>
        /// <param name="usuarioId">Actor autenticado que consulta el activo.</param>
        /// <param name="durationMs">Duración observada de la operación.</param>
        /// <param name="errorCode">Código funcional controlado o nulo en éxito.</param>
        /// <param name="metaStatus">Resultado operativo controlado de la lectura.</param>
        private void RegistrarResultadoEstadoActivo(
            string requestId,
            int usuarioId,
            long durationMs,
            string? errorCode,
            string metaStatus)
        {
            _logger?.LogInformation(
                "radicacion_estado_activo Stage {Stage} Operation {Operation} RequestId {RequestId} UsuarioId {UsuarioId} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
                "lookup",
                "consultar-estado-activo",
                requestId,
                usuarioId,
                durationMs,
                errorCode,
                metaStatus);
        }

        /// <summary>Adjunta diagnóstico controlado a un fallo existente sin cambiar su código, mensaje ni estado HTTP.</summary>
        /// <param name="respuesta">Fallo funcional compatible y correlacionado con la solicitud.</param>
        /// <param name="diagnostico">Causa interna del proveedor o dependencia sin causa disponible.</param>
        /// <returns>La misma respuesta con etapa, operación y descripción técnica permitidas en Production.</returns>
        private static AppResponses<RadicacionPendienteEstadoActivoDto> AgregarDiagnosticoEstadoActivo(
            AppResponses<RadicacionPendienteEstadoActivoDto> respuesta, DatabaseOperationDiagnostics diagnostico)
        {
            var metadata = diagnostico.Cause == null
                ? new Dictionary<string, object?>
                {
                    ["TechnicalCode"] = "RADICACION_ACTIVO_CAUSE_UNAVAILABLE",
                    ["TechnicalDetail"] = "Una dependencia no pudo completar la consulta; la causa especifica no esta disponible."
                }
                : WorkflowTerminationDiagnostics.ToMetadata(WorkflowTerminationDiagnostics.FromException(
                    new DatabaseOperationDiagnosticException(diagnostico)));
            metadata["Stage"] = "lookup";
            metadata["Operation"] = "consultar-estado-activo";
            respuesta.meta!.Metadata = metadata;
            return respuesta;
        }

        /// <summary>Proyecta el estado persistido y su ruta efectiva conservando los indicadores de gestión documental existentes.</summary>
        /// <param name="row">Estado autorizado con clave concreta del trámite y dirección persistida.</param>
        /// <param name="effectiveRoute">Ruta resuelta desde la tarea existente o nula si no pudo acreditarse.</param>
        /// <returns>Estado y contexto documental con las identidades de sus respectivos dominios.</returns>
        private static RadicacionPendienteEstadoActivoDto MapearEstadoActivoDocumental(RadicacionPendienteEstadoActivoRow row, int? effectiveRoute)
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
                ContextoDocumental = ContextoDocumentalRadicacionMapper.CrearContextoDocumental(
                    row.id_tipo_tramite, row.tipo_plantilla_radicado, row.id_gabinete, row.nombre_gabinete,
                    row.nombre_tramite, row.util_estado_pendiente_rad == 1, effectiveRoute, row.id_ruta_workflow_configurada)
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

        /// <summary>Rechaza una entrada o configuración inválida conservando su campo funcional y correlación.</summary>
        /// <param name="field">Campo permitido que explica el rechazo de validación.</param>
        /// <param name="message">Descripción funcional controlada del rechazo.</param>
        /// <param name="requestId">Identificador de correlación de la solicitud.</param>
        /// <returns>Fallo de validación compatible con diagnóstico público seguro.</returns>
        private static AppResponses<RadicacionPendienteEstadoActivoDto> CrearValidacionEstadoActivo(
            string field,
            string message,
            string requestId)
        {
            return CrearFalloEstadoActivo(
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

        /// <summary>Construye el fallo funcional compatible con el código y correlación existentes, normalizando cualquier error delegado.</summary>
        /// <param name="code">Código público controlado de la operación.</param>
        /// <param name="message">Mensaje funcional controlado cuyo significado se conserva.</param>
        /// <param name="userMessage">Descripción segura para el consumidor.</param>
        /// <param name="requestId">Identificador de correlación HTTP.</param>
        /// <param name="errors">Errores internos opcionales; sus textos libres no se publican.</param>
        /// <returns>Fallo AppResponses con código público, mensaje funcional y correlación seguros.</returns>
        private static AppResponses<RadicacionPendienteEstadoActivoDto> CrearFalloEstadoActivo(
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
                    : NormalizarErroresEstadoActivo(errors, code, userMessage),
                meta = new AppMeta
                {
                    Status = "ERROR",
                    RequestId = requestId,
                    ResponseVersion = "1.0",
                    Metadata = new Dictionary<string, object?>
                    {
                        ["Stage"] = "validation",
                        ["Operation"] = "consultar-estado-activo",
                        ["TechnicalCode"] = "RADICACION_ACTIVO_CONTEXT_INVALID",
                        ["TechnicalDetail"] = userMessage
                    }
                }
            };
        }

        /// <summary>Proyecta errores de dependencia mediante campos permitidos sin publicar texto del proveedor, ni siquiera tras prefijos largos.</summary>
        /// <param name="errors">Errores internos cuyo contenido libre no se considera seguro para HTTP.</param>
        /// <param name="code">Código funcional de la operación que se conserva como respaldo.</param>
        /// <param name="userMessage">Descripción funcional controlada de esta operación.</param>
        /// <returns>Errores con códigos conocidos y texto funcional permitido; la causa técnica se conserva por el canal interno.</returns>
        private static object[] NormalizarErroresEstadoActivo(object[] errors, string code, string userMessage)
            => errors.Select(error => (object)new AppError
            {
                Type = "Error",
                Code = error is AppError app && app.Code is "RADICACION_ACTIVO_VALIDATION" or "RADICACION_ACTIVO_REPOSITORY_ERROR" or "RADICACION_ACTIVO_UNEXPECTED"
                    ? app.Code : code,
                Message = userMessage,
                Field = error is AppError campo && campo.Field is "idUsuarioGestion" or "defaultDbAlias" or "usuarioGestion" or "usuarioGestion.data.Relacion_Id_Usuario_Radicacion" or "plantilla" or "id_usuario_radicado" ? campo.Field : null,
                UserMessage = userMessage
            }).ToArray();
    }
}
