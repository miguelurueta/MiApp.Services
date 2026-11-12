using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.Tramite.Errors;
using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Repository.Repositorio.Workflow.Flujo;
using MiApp.Repository.Repositorio.Workflow.Grupo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Workflow.RutaTrabajo;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface ITomarRadicadoPendienteService
    {
        Task<AppResponses<TomarRadicadoPendienteResponseDto>> TomaPendiente(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string? requestId = null);
    }

    public interface ITomarRadicadoPendienteWorkflowProvisioner
    {
        /// <summary>Obtiene la tarea persistida o prepara una tarea inicial nueva con la configuración del pendiente y el actor autenticado.</summary>
        /// <param name="registro">Configuración persistida del pendiente, incluida la modalidad que determina su gestión en Radicación.</param>
        /// <param name="idUsuarioGestion">Actor autenticado cuya relación Workflow se consulta en servidor.</param>
        /// <param name="defaultDbAlias">Alias DA para consultar la identidad de Gestión.</param>
        /// <param name="defaultDbAliasWorkflow">Alias Workflow requerido si debe crearse una tarea.</param>
        /// <param name="request">Solicitud compatible; su identificador de tarea no reemplaza el vínculo persistido.</param>
        /// <param name="requestId">Correlación de la respuesta y el diagnóstico seguro.</param>
        /// <returns>Identificador de la tarea existente o creada, o un fallo controlado de preparación.</returns>
        Task<AppResponses<long>> ObtieneOTomaTareaWorkflow(
            TomarRadicadoPendienteRegistroRow registro,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string requestId);
    }

    public sealed class TomarRadicadoPendienteService : ITomarRadicadoPendienteService
    {
        private const string ActiveBlockMessage = "Tarea asignada para gestion y asignacion, debe terminar la tarea actual o subirla a estado pendiente para continuar con la asignacion.";

        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly ITomarRadicadoPendienteRepository _tomarPendienteRepository;
        private readonly ITomarRadicadoPendienteWorkflowProvisioner _workflowProvisioner;
        private readonly ILogger<TomarRadicadoPendienteService> _logger;

        public TomarRadicadoPendienteService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            ITomarRadicadoPendienteRepository tomarPendienteRepository,
            ITomarRadicadoPendienteWorkflowProvisioner workflowProvisioner,
            ILogger<TomarRadicadoPendienteService>? logger = null)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _tomarPendienteRepository = tomarPendienteRepository;
            _workflowProvisioner = workflowProvisioner;
            _logger = logger ?? NullLogger<TomarRadicadoPendienteService>.Instance;
        }

        /// <summary>Coordina la toma validada del pendiente y registra su resultado con correlación y diagnóstico seguro.</summary>
        /// <param name="idEstadoRadicado">Estado DA pendiente que solicita activar el actor.</param>
        /// <param name="idUsuarioGestion">Actor Gestión autenticado cuya relación radicadora se valida.</param>
        /// <param name="defaultDbAlias">Alias DA obtenido de la sesión autenticada.</param>
        /// <param name="defaultDbAliasWorkflow">Alias Workflow utilizado cuando la modalidad exige tarea.</param>
        /// <param name="request">Contexto opcional de la tarea que acompaña la toma.</param>
        /// <param name="requestId">Identificador de la solicitud compartido entre respuesta y log.</param>
        /// <returns>Resultado funcional de activación o fallo compatible con metadata técnica segura.</returns>
        public async Task<AppResponses<TomarRadicadoPendienteResponseDto>> TomaPendiente(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string? requestId = null)
        {
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            var duration = Stopwatch.StartNew();
            var result = await TomarRadicadoPendienteConValidacionesAsync(idEstadoRadicado, idUsuarioGestion, defaultDbAlias,
                defaultDbAliasWorkflow, request, requestId);
            var metadata = result.meta?.Metadata;
            // La frontera HTTP registra estos rechazos sin incluir identidades documentales.
            if (metadata?.GetValueOrDefault("Operation") is "read-da-template" or "revalidate-da-template" or "validate-da-procedure-template" or "read-da-procedure")
                return result;
            _logger.LogInformation("Take pending RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId} IdEstadoRadicado {IdEstadoRadicado} HasWorkflowTask {HasWorkflowTask} WorkflowFueCreado {WorkflowFueCreado}",
                requestId, metadata?.GetValueOrDefault("Stage") ?? "completed",
                metadata?.GetValueOrDefault("Operation") ?? "take-pending",
                result.errors?.OfType<AppError>().FirstOrDefault()?.Code,
                metadata?.GetValueOrDefault("TechnicalCode"), metadata?.GetValueOrDefault("TechnicalDetail"),
                result.meta?.Status, duration.ElapsedMilliseconds, idUsuarioGestion > 0 ? idUsuarioGestion : null,
                idEstadoRadicado, result.data?.IdTareaWorkflow > 0, result.data?.MetadataOperativa.WorkflowFueCreado);
            return result;
        }

        /// <summary>Valida propietario, modalidad y tarea del pendiente antes de activar su estado bajo exclusión DA.</summary>
        /// <param name="idEstadoRadicado">Identificador del estado pendiente que se intenta tomar.</param>
        /// <param name="idUsuarioGestion">Actor autenticado cuya relación radicadora debe conservarse.</param>
        /// <param name="defaultDbAlias">Alias DA del contexto autenticado.</param>
        /// <param name="defaultDbAliasWorkflow">Alias Workflow requerido solo por modalidades que usan tarea.</param>
        /// <param name="request">Datos opcionales de la tarea y contexto de toma.</param>
        /// <param name="requestId">Correlación de la respuesta y del evento técnico seguro.</param>
        /// <returns>Estado activado o fallo funcional compatible con causa técnica sanitizada cuando está disponible.</returns>
        private async Task<AppResponses<TomarRadicadoPendienteResponseDto>> TomarRadicadoPendienteConValidacionesAsync(
            long idEstadoRadicado,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string? requestId = null)
        {
            var stopwatch = Stopwatch.StartNew();
            requestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
            if (idEstadoRadicado <= 0)
            {
                return Validation("idEstadoRadicado", "IdEstadoRadicado requerido", requestId);
            }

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
                var idUsuarioRadicacion = await ResolveUsuarioRadicacion(idUsuarioGestion, defaultDbAlias, requestId);
                if (!idUsuarioRadicacion.success)
                {
                    return Failure(
                        FirstCode(idUsuarioRadicacion.errors, "RADICACION_TOMAR_PENDIENTE_VALIDATION"),
                        "No fue posible resolver el usuario radicador relacionado.",
                        "No fue posible validar el usuario autenticado.",
                        requestId,
                        "usuarioGestion",
                        idUsuarioRadicacion.errors);
                }
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);
                if (!plantilla.success || plantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<TomarRadicadoPendienteResponseDto>(
                        plantilla, requestId, "RADICACION_TOMAR_PENDIENTE_VALIDATION",
                        "No fue posible validar la plantilla de radicacion.", campo: "plantilla");
                }

                var registro = await _tomarPendienteRepository.SolicitaRegistro(idEstadoRadicado, defaultDbAlias);
                if (!registro.success || registro.data == null)
                {
                    return Failure(
                        FirstCode(registro.errors, registro.success ? "RADICACION_TOMAR_PENDIENTE_NOT_FOUND" : "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR"),
                        registro.success ? "Registro no encontrado" : "No fue posible consultar el radicado pendiente.",
                        registro.success ? "No se encontro el radicado pendiente solicitado." : "No fue posible consultar el radicado pendiente.",
                        requestId,
                        "idEstadoRadicado",
                        registro.errors);
                }

                if (registro.data.IdUsuarioRadicador != idUsuarioRadicacion.data)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_FORBIDDEN",
                        "El radicado no pertenece al usuario radicador relacionado.",
                        "No tiene permisos para tomar este radicado pendiente.",
                        requestId,
                        "idEstadoRadicado");
                }

                if (registro.data.IdPlantilla != plantilla.data.id_Plantilla)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_FORBIDDEN",
                        "El radicado no pertenece a la plantilla default de radicacion.",
                        "No tiene permisos para tomar este radicado pendiente.",
                        requestId,
                        "idEstadoRadicado");
                }

                if (registro.data.Estado == 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_ALREADY_ACTIVE",
                        "El radicado ya se encuentra activo.",
                        "El radicado ya esta activo para gestion documental.",
                        requestId,
                        "estado");
                }

                if (registro.data.Estado != 1)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_INVALID_STATE",
                        "El radicado no esta en estado pendiente.",
                        "Solo se pueden tomar radicados en estado pendiente.",
                        requestId,
                        "estado");
                }

                var activo = await _tomarPendienteRepository.SolicitaActivoExistente(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion.data,
                    idEstadoRadicado,
                    defaultDbAlias);
                if (!activo.success)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR",
                        "No fue posible validar activo existente.",
                        "No fue posible validar si ya existe un radicado activo.",
                        requestId,
                        "idUsuarioRadicador",
                        activo.errors);
                }

                if (activo.data != null && activo.data.IdEstadoRadicado > 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_ACTIVE_EXISTS",
                        ActiveBlockMessage,
                        ActiveBlockMessage,
                        requestId,
                        "estado");
                }

                _logger.LogInformation("Take pending module RequestId {RequestId} IdEstadoRadicado {IdEstadoRadicado} Module {Module}",
                    requestId, idEstadoRadicado, registro.data.UtilTipoModuloEnvio);
                if (registro.data.UtilTipoModuloEnvio is not (2 or 3))
                {
                    return Failure("RADICACION_TOMAR_PENDIENTE_MODULE_TYPE_UNSUPPORTED",
                        "El tipo de módulo del trámite no está soportado.",
                        "El trámite no permite tomar este radicado pendiente. Revise su configuración.",
                        requestId, "tipoModuloEnvio");
                }

                long? idTareaWorkflow = null;
                var workflowFueCreado = false;
                if (registro.data.UtilTipoModuloEnvio == 2)
                {
                    if (registro.data.IdTareaWorkflow > 0)
                        idTareaWorkflow = registro.data.IdTareaWorkflow;
                    else
                    {
                        var workflow = await _workflowProvisioner.ObtieneOTomaTareaWorkflow(
                            registro.data,
                            idUsuarioGestion,
                            defaultDbAlias,
                            defaultDbAliasWorkflow,
                            request,
                            requestId);
                        if (!workflow.success || workflow.data <= 0)
                        {
                            return Failure(
                                FirstCode(workflow.errors, "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ERROR"),
                                "No fue posible obtener o crear la tarea workflow.",
                                "No fue posible preparar el flujo documental para tomar el radicado.",
                                requestId,
                                "idTareaWorkflow",
                                workflow.errors, workflow.meta);
                        }

                        idTareaWorkflow = workflow.data;
                        workflowFueCreado = true;
                    }
                }

                var update = await _tomarPendienteRepository.TomaPendiente(
                    idEstadoRadicado,
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion.data,
                    idTareaWorkflow,
                    defaultDbAlias);
                if (!update.success)
                {
                    return Failure(
                        FirstCode(update.errors, "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR"),
                        "No fue posible actualizar el estado del radicado.",
                        "No fue posible tomar el radicado pendiente.",
                        requestId,
                        "idEstadoRadicado",
                        update.errors);
                }

                if (update.data > 1)
                    return TomarRadicadoPendienteErrors.InvalidRowCount<TomarRadicadoPendienteResponseDto>(requestId);

                if (update.data != 1)
                {
                    return Failure(
                        update.data == 0 ? "RADICACION_TOMAR_PENDIENTE_CONCURRENCY" : "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR",
                        "La transicion no afecto exactamente un registro.",
                        "El radicado cambio de estado antes de completar la operacion.",
                        requestId,
                        "idEstadoRadicado");
                }

                stopwatch.Stop();
                return CrearRespuestaTomaConfirmada(
                    registro.data,
                    idTareaWorkflow,
                    workflowFueCreado,
                    stopwatch.ElapsedMilliseconds,
                    requestId);
            }
            catch (DatabaseOperationDiagnosticException ex)
            {
                return TomarRadicadoPendienteErrors.Failure<TomarRadicadoPendienteResponseDto>(
                    "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR", requestId, diagnostic: ex.Diagnostic);
            }
            catch (Exception ex)
            {
                var diagnostic=new DatabaseOperationDiagnostics();
                diagnostic.Capture("take-pending", ex);
                return TomarRadicadoPendienteErrors.Failure<TomarRadicadoPendienteResponseDto>(
                    "RADICACION_TOMAR_PENDIENTE_UNEXPECTED", requestId, diagnostic: diagnostic);
            }
        }

        private async Task<AppResponses<int>> ResolveUsuarioRadicacion(
            int idUsuarioGestion,
            string defaultDbAlias,
            string requestId)
        {
            var usuarioGestion = await TomarDatabaseCall.Run(diagnostic => _remitDestInternoRepository
                .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias, diagnostic));
            if (!usuarioGestion.success || usuarioGestion.data == null || usuarioGestion.data.Relacion_Id_Usuario_Radicacion <= 0)
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = $"No fue posible resolver el usuario radicador relacionado. Code=RADICACION_TOMAR_PENDIENTE_VALIDATION; requestId={requestId}",
                    data = 0,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Validation",
                            Code = "RADICACION_TOMAR_PENDIENTE_VALIDATION",
                            Message = "No fue posible resolver el usuario radicador relacionado.",
                            UserMessage = "No fue posible validar el usuario autenticado.",
                            Field = "usuarioGestion"
                        }
                    ],
                    meta = ErrorMeta(requestId)
                };
            }

            return new AppResponses<int>
            {
                success = true,
                message = "OK",
                data = usuarioGestion.data.Relacion_Id_Usuario_Radicacion,
                errors = [],
                meta = SuccessMeta(requestId, "ok")
            };
        }

        /// <summary>Construye la respuesta documental tras confirmar la transición del pendiente, conservando clave concreta y dirección persistida.</summary>
        /// <param name="row">Estado autorizado que se tomó; su clasificación interna no identifica el trámite documental.</param>
        /// <param name="idTareaWorkflow">Tarea acreditada de la modalidad o nula en soporte documental.</param>
        /// <param name="workflowFueCreado">Indica si la operación creó la tarea.</param>
        /// <param name="durationMs">Duración observada de la toma.</param>
        /// <param name="requestId">Correlación de la respuesta y el registro operativo.</param>
        /// <returns>Respuesta compatible con estado 0 y contexto documental confirmado.</returns>
        private static AppResponses<TomarRadicadoPendienteResponseDto> CrearRespuestaTomaConfirmada(
            TomarRadicadoPendienteRegistroRow row,
            long? idTareaWorkflow,
            bool workflowFueCreado,
            long durationMs,
            string requestId)
        {
            return new AppResponses<TomarRadicadoPendienteResponseDto>
            {
                success = true,
                message = "OK",
                data = new TomarRadicadoPendienteResponseDto
                {
                    IdEstadoRadicado = row.IdEstadoRadicado,
                    IdRadicado = row.IdRadicado,
                    ConsecutivoRadicado = row.ConsecutivoRadicado ?? string.Empty,
                    IdTareaWorkflow = idTareaWorkflow,
                    EstadoAnterior = 1,
                    EstadoActual = 0,
                    RequiereGestionDocumental = true,
                    TieneTramiteDocumentalActivoEstado0 = true,
                    DestinoPostRegistro = "documentos",
                    ContextoDocumental = ContextoDocumentalRadicacionMapper.CrearContextoDocumental(
                        row.IdTipoDocEntrante, row.TipoPlantillaRadicado, row.IdGabinete, row.NombreGabinete,
                        row.NombreTramite, row.UtilEstadoPendienteRad == 1, rutaConfigurada: row.IdRutaWorkflow),
                    MetadataOperativa = new TomarRadicadoPendienteMetadataOperativaDto
                    {
                        WorkflowFueCreado = workflowFueCreado,
                        MetaStatus = "ok",
                        DurationMs = durationMs,
                        RequestId = requestId
                    }
                },
                errors = [],
                meta = SuccessMeta(requestId, "ok")
            };
        }

        private static AppResponses<TomarRadicadoPendienteResponseDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure(
                "RADICACION_TOMAR_PENDIENTE_VALIDATION",
                message,
                message,
                requestId,
                field);
        }

        private static AppResponses<TomarRadicadoPendienteResponseDto> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            string? field = null,
            object[]? errors = null, AppMeta? projectedMeta = null)
            {
            var result = TomarRadicadoPendienteErrors.Failure<TomarRadicadoPendienteResponseDto>(code, requestId, field, errors);
            if (TomarRadicadoPendienteErrors.SafeProjection(projectedMeta, requestId) is { } safeMeta)
                result.meta = safeMeta;
            return result;
        }



        private static string FirstCode(object[]? errors, string fallback)
        {
            return TomarRadicadoPendienteErrors.KnownCode(errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code))?.Code, fallback);
        }

        private static AppMeta SuccessMeta(string requestId, string status) =>
            new()
            {
                Status = status,
                RequestId = requestId,
                ResponseVersion = "1.0"
            };

        private static AppMeta ErrorMeta(string requestId) =>
            new()
            {
                Status = "ERROR",
                RequestId = requestId,
                ResponseVersion = "1.0"
            };


    }

    public sealed class TomarRadicadoPendienteWorkflowProvisioner : ITomarRadicadoPendienteWorkflowProvisioner
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISolicitaEstructuraRutaWorkflowService _rutaWorkflowService;
        private readonly ISolicitaDatosActividadInicioFlujoRepository _actividadInicioRepository;
        private readonly IUsuarioWorkflowR _usuarioWorkflowRepository;
        private readonly IGruposWorkflowR _gruposWorkflowRepository;
        private readonly IRegistroRadicadoTareaWorkflowRepository _registroTareaWorkflowRepository;

        public TomarRadicadoPendienteWorkflowProvisioner(
            IRemitDestInternoR remitDestInternoRepository,
            ISolicitaEstructuraRutaWorkflowService rutaWorkflowService,
            ISolicitaDatosActividadInicioFlujoRepository actividadInicioRepository,
            IUsuarioWorkflowR usuarioWorkflowRepository,
            IGruposWorkflowR gruposWorkflowRepository,
            IRegistroRadicadoTareaWorkflowRepository registroTareaWorkflowRepository)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _rutaWorkflowService = rutaWorkflowService;
            _actividadInicioRepository = actividadInicioRepository;
            _usuarioWorkflowRepository = usuarioWorkflowRepository;
            _gruposWorkflowRepository = gruposWorkflowRepository;
            _registroTareaWorkflowRepository = registroTareaWorkflowRepository;
        }

        /// <summary>Crea la tarea inicial de un pendiente sin vínculo; conserva una tarea existente y distingue el nodo del flujo de la actividad del actor.</summary>
        /// <param name="registro">Configuración persistida del pendiente, incluida la modalidad que determina su gestión en Radicación.</param>
        /// <param name="idUsuarioGestion">Actor autenticado cuya relación Workflow se consulta en servidor.</param>
        /// <param name="defaultDbAlias">Alias DA para consultar la identidad de Gestión.</param>
        /// <param name="defaultDbAliasWorkflow">Alias Workflow requerido si debe crearse una tarea.</param>
        /// <param name="request">Solicitud compatible; su identificador de tarea no reemplaza el vínculo persistido.</param>
        /// <param name="requestId">Correlación de la respuesta y el diagnóstico seguro.</param>
        /// <returns>Identificador de la tarea existente o creada, o un fallo controlado de preparación.</returns>
        public async Task<AppResponses<long>> ObtieneOTomaTareaWorkflow(
            TomarRadicadoPendienteRegistroRow registro,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string requestId)
        {
            if (registro.IdTareaWorkflow > 0)
            {
                return Success(registro.IdTareaWorkflow, requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return Failure(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ALIAS_REQUIRED",
                    "Claim defaulaliaswf requerido para crear tarea workflow.",
                    "No fue posible preparar el flujo documental.",
                    requestId,
                    "defaulaliaswf");
            }

            try
            {
                var usuarioGestion = await TomarDatabaseCall.Run(diagnostic => _remitDestInternoRepository.SolicitaEstructuraIdUsuarioGestion(
                    idUsuarioGestion,
                    defaultDbAlias, diagnostic));
                if (!usuarioGestion.success || usuarioGestion.data == null || usuarioGestion.data.Relacion_Workflow <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_USER",
                        "El usuario de gestion no tiene relacion workflow valida.",
                        "No fue posible preparar el usuario workflow para tomar el radicado.",
                        requestId,
                        "Relacion_Workflow");
                }

                var usuarioWorkflow = await TomarDatabaseCall.Run(diagnostic => _usuarioWorkflowRepository.SolicitaEstructuraIdUsuarioWorkflowId(
                    usuarioGestion.data.Relacion_Workflow,
                    defaultDbAliasWorkflow, diagnostic));
                if (!usuarioWorkflow.Success || usuarioWorkflow.Data == null || usuarioWorkflow.Data.idU_suario <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_USER",
                        usuarioWorkflow.ErrorMessage ?? usuarioWorkflow.Message,
                        "No fue posible preparar el usuario workflow para tomar el radicado.",
                        requestId,
                        "Relacion_Workflow");
                }

                var grupo = await TomarDatabaseCall.Run(diagnostic => _gruposWorkflowRepository.SolicitaIdActividadRelacionadaGrupo(
                    usuarioWorkflow.Data.Grupos_Workflow_Id_Grupo,
                    defaultDbAliasWorkflow, diagnostic));
                if (!grupo.Success || grupo.Data == null || grupo.Data.id_Actividad <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_GROUP",
                        grupo.ErrorMessage ?? grupo.Message,
                        "No fue posible resolver la actividad workflow de asignacion.",
                        requestId,
                        "Grupos_Workflow_Id_Grupo");
                }

                if (registro.IdFlujoTrabajo <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_FLOW",
                        "El tipo documental no tiene flujo workflow configurado.",
                        "No fue posible resolver el flujo documental del radicado.",
                        requestId,
                        "ID_WF_FLUJOS_TRABAJO");
                }

                var actividadInicio = await TomarDatabaseCall.Run(diagnostic => _actividadInicioRepository.SolicitaDatosActividadInicioFlujoAsync(
                    registro.IdFlujoTrabajo,
                    defaultDbAliasWorkflow, diagnostic));
                if (!actividadInicio.success || actividadInicio.data == null || actividadInicio.data.IdRegistroActividadFlujoTrabajo <= 0 || actividadInicio.data.IdActividadFlujoTrabajo <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ACTIVITY",
                        actividadInicio.message,
                        "No fue posible resolver la actividad inicial del flujo documental.",
                        requestId,
                        "idFlujoTrabajo");
                }

                var ruta = await ResolveRuta(registro, defaultDbAliasWorkflow, requestId);
                if (!ruta.success || ruta.data == null)
                {
                    return Failure(
                        FirstCode(ruta.errors, "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ROUTE"),
                        ruta.message,
                        "No fue posible resolver la ruta workflow del radicado.",
                        requestId,
                        "idRutaWorkflow",
                        ruta.errors);
                }

                var idGabinete = registro.CodigoGabineteWorkflow > 0
                    ? registro.CodigoGabineteWorkflow
                    : Convert.ToInt32(registro.IdGabinete.GetValueOrDefault(0));
                if (idGabinete <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_CABINET",
                        "El radicado no tiene gabinete workflow valido.",
                        "No fue posible resolver el gabinete documental del radicado.",
                        requestId,
                        "idGabinete");
                }

                var result = await TomarDatabaseCall.Run(diagnostic => _registroTareaWorkflowRepository.RegistrarTareaWorkflowAsync(
                    ruta.data.id_Ruta,
                    ruta.data.Nombre_Ruta,
                    idGabinete,
                    null,
                    grupo.Data.id_Actividad,
                    usuarioWorkflow.Data.idU_suario,
                    registro.IdFlujoTrabajo,
                    actividadInicio.data.IdRegistroActividadFlujoTrabajo,
                    actividadInicio.data.IdUsuarioWorkflowFlujoTrabajo,
                    estadoActividaModuloRad: registro.UtilTipoModuloEnvio == 2 ? 1 : 0,
                    estadoModuloRadicado: registro.ActivoModuloRespuesta,
                    estadoRecuperacionFlujoTrabajo: 0,
                    [],
                    DateTime.Now,
                    defaultDbAliasWorkflow, diagnostic));
                if (!result.success || result.data == null || result.data.idTareaWorkflow <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_CREATE",
                        result.message,
                        "No fue posible crear la tarea workflow del radicado.",
                        requestId,
                        "idTareaWorkflow",
                        result.errors);
                }

                return Success(result.data.idTareaWorkflow, requestId);
            }
            catch (DatabaseOperationDiagnosticException ex)
            {
                return TomarRadicadoPendienteErrors.Failure<long>(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ERROR", requestId, diagnostic: ex.Diagnostic);
            }
            catch (Exception ex)
            {
                var diagnostic=new DatabaseOperationDiagnostics();
                diagnostic.Capture("recover-workflow", ex);
                return TomarRadicadoPendienteErrors.Failure<long>(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ERROR", requestId, diagnostic: diagnostic);
            }
        }

        private async Task<AppResponses<SolicitaEstructuraRutaWorkflowDto>> ResolveRuta(
            TomarRadicadoPendienteRegistroRow registro,
            string defaultDbAliasWorkflow,
            string requestId)
        {
            var rutas = await TomarDatabaseCall.Run(diagnostic => _rutaWorkflowService.SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow, diagnostic));
            if (!rutas.success || rutas.data == null || rutas.data.Count == 0)
            {
                return Failure<SolicitaEstructuraRutaWorkflowDto>(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ROUTE",
                    rutas.message,
                    "No fue posible resolver la ruta workflow.",
                    requestId,
                    "idRutaWorkflow",
                    rutas.errors);
            }

            var ruta = registro.IdRutaWorkflow > 0
                ? rutas.data.FirstOrDefault(r => r.id_Ruta == registro.IdRutaWorkflow)
                : rutas.data.FirstOrDefault();
            if (ruta == null || ruta.id_Ruta <= 0 || string.IsNullOrWhiteSpace(ruta.Nombre_Ruta))
            {
                return Failure<SolicitaEstructuraRutaWorkflowDto>(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ROUTE",
                    "No existe ruta workflow activa valida.",
                    "No fue posible resolver la ruta workflow.",
                    requestId,
                    "idRutaWorkflow");
            }

            return new AppResponses<SolicitaEstructuraRutaWorkflowDto>
            {
                success = true,
                message = "OK",
                data = ruta,
                errors = []
            };
        }

        private static AppResponses<long> Success(long idTareaWorkflow, string requestId) =>
            new()
            {
                success = true,
                message = "OK",
                data = idTareaWorkflow,
                errors = [],
                meta = new AppMeta
                {
                    Status = "ok",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };

        private static AppResponses<long> Failure(
            string code,
            string message,
            string userMessage,
            string requestId,
            string? field = null,
            object[]? errors = null)
        {
            return Failure<long>(code, message, userMessage, requestId, field, errors);
        }

        private static AppResponses<T> Failure<T>(
            string code,
            string message,
            string userMessage,
            string requestId,
            string? field = null,
            object[]? errors = null)
            => TomarRadicadoPendienteErrors.Failure<T>(code, requestId, field, errors);

        private static string FirstCode(object[]? errors, string fallback)
        {
            return TomarRadicadoPendienteErrors.KnownCode(errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code))?.Code, fallback);
        }


    }
}
