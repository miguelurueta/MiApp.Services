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

        public TomarRadicadoPendienteService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            ITomarRadicadoPendienteRepository tomarPendienteRepository,
            ITomarRadicadoPendienteWorkflowProvisioner workflowProvisioner)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _tomarPendienteRepository = tomarPendienteRepository;
            _workflowProvisioner = workflowProvisioner;
        }

        public async Task<AppResponses<TomarRadicadoPendienteResponseDto>> TomaPendiente(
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

                var plantilla = await _plantillaRepository.SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);
                if (!plantilla.success || plantilla.data == null || plantilla.data.id_Plantilla <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_VALIDATION",
                        "No fue posible resolver la plantilla default de radicacion.",
                        "No fue posible validar la plantilla de radicacion.",
                        requestId,
                        "plantilla");
                }

                var registro = await _tomarPendienteRepository.SolicitaRegistro(idEstadoRadicado, defaultDbAlias);
                if (!registro.success || registro.data == null)
                {
                    return Failure(
                        FirstCode(registro.errors, "RADICACION_TOMAR_PENDIENTE_NOT_FOUND"),
                        "Registro no encontrado",
                        "No se encontro el radicado pendiente solicitado.",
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
                        workflow.errors);
                }

                var update = await _tomarPendienteRepository.TomaPendiente(
                    idEstadoRadicado,
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion.data,
                    workflow.data,
                    defaultDbAlias);
                if (!update.success)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_REPOSITORY_ERROR",
                        "No fue posible actualizar el estado del radicado.",
                        "No fue posible tomar el radicado pendiente.",
                        requestId,
                        "idEstadoRadicado",
                        update.errors);
                }

                if (update.data != 1)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_CONCURRENCY",
                        "La transicion no afecto exactamente un registro.",
                        "El radicado cambio de estado antes de completar la operacion.",
                        requestId,
                        "idEstadoRadicado");
                }

                stopwatch.Stop();
                return Success(
                    registro.data,
                    workflow.data,
                    WorkflowWasCreated(registro.data, request, workflow.data),
                    stopwatch.ElapsedMilliseconds,
                    requestId);
            }
            catch
            {
                return Failure(
                    "RADICACION_TOMAR_PENDIENTE_UNEXPECTED",
                    "Error inesperado al tomar radicado pendiente",
                    "No fue posible tomar el radicado pendiente.",
                    requestId);
            }
        }

        private async Task<AppResponses<int>> ResolveUsuarioRadicacion(
            int idUsuarioGestion,
            string defaultDbAlias,
            string requestId)
        {
            var usuarioGestion = await _remitDestInternoRepository
                .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);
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

        private static bool WorkflowWasCreated(
            TomarRadicadoPendienteRegistroRow row,
            TomarRadicadoPendienteRequestDto? request,
            long idTareaWorkflow)
        {
            var requestTask = request?.IdTareaWorkflow.GetValueOrDefault(0) ?? 0;
            return row.IdTareaWorkflow <= 0 && requestTask <= 0 && idTareaWorkflow > 0;
        }

        private static AppResponses<TomarRadicadoPendienteResponseDto> Success(
            TomarRadicadoPendienteRegistroRow row,
            long idTareaWorkflow,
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
                    ContextoDocumental = new RadicacionPendienteContextoDocumentalDto
                    {
                        IdGabinete = row.IdGabinete,
                        NombreGabinete = row.NombreGabinete,
                        IdTipoTramite = row.IdTipoTramite,
                        NombreTramite = row.NombreTramite,
                        UtilEstadoPendienteRad = row.UtilEstadoPendienteRad == 1
                    },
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
            object[]? errors = null)
        {
            return new AppResponses<TomarRadicadoPendienteResponseDto>
            {
                success = false,
                message = $"{Sanitize(message)}. Code={code}; requestId={requestId}",
                data = null!,
                errors = errors == null || errors.Length == 0
                    ?
                    [
                        new AppError
                        {
                            Type = "Error",
                            Code = code,
                            Message = Sanitize(message),
                            UserMessage = userMessage,
                            Field = field
                        }
                    ]
                    : NormalizeErrors(errors, code, userMessage),
                meta = ErrorMeta(requestId)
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

        private static string FirstCode(object[]? errors, string fallback)
        {
            return errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code))?.Code ?? fallback;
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

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Error sanitizado";
            }

            var sanitized = value.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("password", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("Bearer ", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains(" at ", StringComparison.OrdinalIgnoreCase))
            {
                return "Error sanitizado";
            }

            return sanitized;
        }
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

        public async Task<AppResponses<long>> ObtieneOTomaTareaWorkflow(
            TomarRadicadoPendienteRegistroRow registro,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultDbAliasWorkflow,
            TomarRadicadoPendienteRequestDto? request,
            string requestId)
        {
            var requestTask = request?.IdTareaWorkflow.GetValueOrDefault(0) ?? 0;
            if (requestTask > 0)
            {
                return Success(requestTask, requestId);
            }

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
                var usuarioGestion = await _remitDestInternoRepository.SolicitaEstructuraIdUsuarioGestion(
                    idUsuarioGestion,
                    defaultDbAlias);
                if (!usuarioGestion.success || usuarioGestion.data == null || usuarioGestion.data.Relacion_Workflow <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_USER",
                        "El usuario de gestion no tiene relacion workflow valida.",
                        "No fue posible preparar el usuario workflow para tomar el radicado.",
                        requestId,
                        "Relacion_Workflow");
                }

                var usuarioWorkflow = await _usuarioWorkflowRepository.SolicitaEstructuraIdUsuarioWorkflowId(
                    usuarioGestion.data.Relacion_Workflow,
                    defaultDbAliasWorkflow);
                if (!usuarioWorkflow.Success || usuarioWorkflow.Data == null || usuarioWorkflow.Data.idU_suario <= 0)
                {
                    return Failure(
                        "RADICACION_TOMAR_PENDIENTE_WORKFLOW_USER",
                        usuarioWorkflow.ErrorMessage ?? usuarioWorkflow.Message,
                        "No fue posible preparar el usuario workflow para tomar el radicado.",
                        requestId,
                        "Relacion_Workflow");
                }

                var grupo = await _gruposWorkflowRepository.SolicitaIdActividadRelacionadaGrupo(
                    usuarioWorkflow.Data.Grupos_Workflow_Id_Grupo,
                    defaultDbAliasWorkflow);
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

                var actividadInicio = await _actividadInicioRepository.SolicitaDatosActividadInicioFlujoAsync(
                    registro.IdFlujoTrabajo,
                    defaultDbAliasWorkflow);
                if (!actividadInicio.success || actividadInicio.data == null || actividadInicio.data.IdActividadFlujoTrabajo <= 0)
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

                var result = await _registroTareaWorkflowRepository.RegistrarTareaWorkflowAsync(
                    ruta.data.id_Ruta,
                    ruta.data.Nombre_Ruta,
                    idGabinete,
                    null,
                    grupo.Data.id_Actividad,
                    usuarioWorkflow.Data.idU_suario,
                    registro.IdFlujoTrabajo,
                    actividadInicio.data.IdActividadFlujoTrabajo,
                    actividadInicio.data.IdUsuarioWorkflowFlujoTrabajo,
                    0,
                    registro.ActivoModuloRespuesta,
                    0,
                    [],
                    DateTime.Now,
                    defaultDbAliasWorkflow);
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
            catch
            {
                return Failure(
                    "RADICACION_TOMAR_PENDIENTE_WORKFLOW_ERROR",
                    "Error inesperado preparando workflow.",
                    "No fue posible preparar el flujo documental para tomar el radicado.",
                    requestId,
                    "workflow");
            }
        }

        private async Task<AppResponses<SolicitaEstructuraRutaWorkflowDto>> ResolveRuta(
            TomarRadicadoPendienteRegistroRow registro,
            string defaultDbAliasWorkflow,
            string requestId)
        {
            var rutas = await _rutaWorkflowService.SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow);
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
        {
            return new AppResponses<T>
            {
                success = false,
                message = $"{Sanitize(message)}. Code={code}; requestId={requestId}",
                data = default!,
                errors = errors == null || errors.Length == 0
                    ?
                    [
                        new AppError
                        {
                            Type = "Workflow",
                            Code = code,
                            Message = Sanitize(message),
                            UserMessage = userMessage,
                            Field = field
                        }
                    ]
                    : errors,
                meta = new AppMeta
                {
                    Status = "ERROR",
                    RequestId = requestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        private static string FirstCode(object[]? errors, string fallback)
        {
            return errors?.OfType<AppError>().FirstOrDefault(e => !string.IsNullOrWhiteSpace(e.Code))?.Code ?? fallback;
        }

        private static string Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "Error sanitizado";
            }

            var sanitized = value.Replace("\r", " ").Replace("\n", " ");
            if (sanitized.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
                || sanitized.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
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
