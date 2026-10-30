using Microsoft.AspNetCore.Http;
using System.Diagnostics;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Radicacion.Tramite.Errors;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Models.Models.GestorDocumental.Common.Audit;
using MiApp.Models.Models.Radicacion.TipoTramite;
using MiApp.Models.Models.Workflow.Flujo;
using MiApp.Models.Models.Workflow.Grupo;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Repository.Repositorio.Workflow.Flujo;
using MiApp.Repository.Repositorio.Workflow.Grupo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Radicacion.RelacionCamposRutaWorklflow;
using MiApp.Services.Service.Radicacion.Configuracion;
using MiApp.Services.Service.Radicacion.PlantillaRadicado;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Workflow.RutaTrabajo;

using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRegistrarRadicacionEntranteService
    {
        /// <summary>Registra el radicado y prepara su tarea inicial con el actor autenticado conservando al destinatario de gestión.</summary>
        /// <param name="request">Solicitud pública de radicación con destinatario y datos documentales.</param>
        /// <param name="idUsuarioGestion">Actor Gestión autenticado, distinto del identificador Workflow y del radicador.</param>
        /// <param name="defaultDbAlias">Alias Gestión del contexto autenticado.</param>
        /// <param name="ipUsuario">Dirección de origen para la auditoría del alta.</param>
        /// <param name="tipoModuloRadicacion">Modalidad pública de radicación; la necesidad de Workflow procede del backend.</param>
        /// <returns>Radicado registrado o validación/fallo controlado del recorrido existente.</returns>
        Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias,
            string ipUsuario,
            int tipoModuloRadicacion);
    }

    public sealed class RegistrarRadicacionEntranteService : IRegistrarRadicacionEntranteService
    {
        private static readonly JsonSerializerOptions E2EDumpJsonOptions = new(JsonSerializerDefaults.Web)
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        private readonly IDetallePlantillaRadicadoR _detallePlantillaRadicadoRepository;
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _systemPlantillaRadicadoRepository;
        private readonly IRegistrarRadicacionEntranteRepository _registrarRepository;
        private readonly IConfiguracionPlantillaService _configuracionPlantillaService;
        private readonly ISolicitaParametrosRadicadosService _solicitaParametrosRadicadosService;
        private readonly ITipoDocEntranteR _tipoDocEntranteRepository;
        private readonly IValidaCamposRadicacionService _validaCamposRadicacionService;
        private readonly IValidaPreRegistroWorkflowService _validaPreRegistroWorkflowService;
        private readonly ISolicitaDatosActividadInicioFlujoRepository _solicitaDatosActividadInicioFlujoRepository;
        private readonly IRaRadEstadosModuloRadicacionR? _raRadEstadosModuloRadicacionRepository;
        private readonly ICurrentUserService _currentUserService;
        private readonly ISolicitaEstructuraRutaWorkflowService? _solicitaEstructuraRutaWorkflowService;
        private readonly ISolicitaExistenciaRadicadoRutaWorkflowService? _solicitaExistenciaRadicadoRutaWorkflowService;
        private readonly IRegistroRadicadoTareaWorkflowRepository? _registroRadicadoTareaWorkflowRepository;
        private readonly IUsuarioWorkflowR? _usuarioWorkflowRepository;
        private readonly IGruposWorkflowR? _gruposWorkflowRepository;
        private readonly ILogger<RegistrarRadicacionEntranteService>? _logger;
        private readonly IConfiguration? _configuration;
        private readonly IWorkflowPreviewIdentityRepository? _identidadWorkflowRepository;
        private readonly IHttpContextAccessor? _httpContextAccessor;
        private readonly Stopwatch _relojPreparacion = Stopwatch.StartNew();

        /// <summary>Compone las dependencias del alta y la validación canónica del propietario Workflow antes de persistir.</summary>
        /// <param name="detallePlantillaRadicadoRepository">Consulta los campos dinámicos de la plantilla que se validan y persisten en el alta.</param>
        /// <param name="remitDestInternoRepository">Consulta la estructura del actor de Gestión y su relación con el radicador.</param>
        /// <param name="systemPlantillaRadicadoRepository">Obtiene la plantilla vigente y su estructura de registro.</param>
        /// <param name="registrarRepository">Persiste el alta de Radicación, sus relaciones y solicitud de respuesta en la transacción existente.</param>
        /// <param name="configuracionPlantillaService">Resuelve la modalidad funcional de la plantilla sin cambiar el módulo técnico de auditoría.</param>
        /// <param name="solicitaParametrosRadicadosService">Resuelve los parámetros canónicos de destinatario, trámite y radicador.</param>
        /// <param name="tipoDocEntranteRepository">Consulta la configuración backend del trámite que determina si se requiere Workflow.</param>
        /// <param name="validaCamposRadicacionService">Valida los campos documentales antes de ejecutar las escrituras del alta.</param>
        /// <param name="validaPreRegistroWorkflowService">Prepara la ruta y relaciones Workflow compatibles con el trámite.</param>
        /// <param name="solicitaDatosActividadInicioFlujoRepository">Consulta la configuración inicial de actividad y usuario específico del flujo.</param>
        /// <param name="raRadEstadosModuloRadicacionRepository">Actualiza los vínculos del estado de Radicación con la tarea recién creada.</param>
        /// <param name="currentUserService">Proporciona la identidad y los aliases del contexto autenticado del servidor.</param>
        /// <param name="solicitaEstructuraRutaWorkflowService">Consulta las rutas Workflow vigentes usadas en las validaciones existentes.</param>
        /// <param name="solicitaExistenciaRadicadoRutaWorkflowService">Comprueba la tarea reutilizable para evitar crear una segunda tarea del radicado.</param>
        /// <param name="registroRadicadoTareaWorkflowRepository">Registra la tarea con los argumentos autorizados, conservando su transacción actual.</param>
        /// <param name="usuarioWorkflowRepository">Consulta la cuenta Workflow del actor y conserva la causa de los fallos de lectura.</param>
        /// <param name="gruposWorkflowRepository">Consulta el grupo del actor y comprueba su actividad y ruta habilitadas.</param>
        /// <param name="logger">Logger estructurado de preparación del alta sin datos documentales ni causas crudas.</param>
        /// <param name="configuration">Configuración existente del volcado E2E controlado.</param>
        /// <param name="identidadWorkflowRepository">Consulta canónica por Gestión que permite detectar identidades Workflow ambiguas.</param>
        /// <param name="httpContextAccessor">Contexto HTTP para correlacionar errores de preparación con TraceIdentifier.</param>
        public RegistrarRadicacionEntranteService(
            IDetallePlantillaRadicadoR detallePlantillaRadicadoRepository,
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR systemPlantillaRadicadoRepository,
            IRegistrarRadicacionEntranteRepository registrarRepository,
            IConfiguracionPlantillaService configuracionPlantillaService,
            ISolicitaParametrosRadicadosService solicitaParametrosRadicadosService,
            ITipoDocEntranteR tipoDocEntranteRepository,
            IValidaCamposRadicacionService validaCamposRadicacionService,
            IValidaPreRegistroWorkflowService validaPreRegistroWorkflowService,
            ISolicitaDatosActividadInicioFlujoRepository solicitaDatosActividadInicioFlujoRepository,
            IRaRadEstadosModuloRadicacionR? raRadEstadosModuloRadicacionRepository,
            ICurrentUserService currentUserService,
            ISolicitaEstructuraRutaWorkflowService? solicitaEstructuraRutaWorkflowService = null,
            ISolicitaExistenciaRadicadoRutaWorkflowService? solicitaExistenciaRadicadoRutaWorkflowService = null,
            IRegistroRadicadoTareaWorkflowRepository? registroRadicadoTareaWorkflowRepository = null,
            IUsuarioWorkflowR? usuarioWorkflowRepository = null,
            IGruposWorkflowR? gruposWorkflowRepository = null,
            ILogger<RegistrarRadicacionEntranteService>? logger = null,
            IConfiguration? configuration = null,
            IWorkflowPreviewIdentityRepository? identidadWorkflowRepository = null,
            IHttpContextAccessor? httpContextAccessor = null)
        {
            _detallePlantillaRadicadoRepository = detallePlantillaRadicadoRepository;
            _remitDestInternoRepository = remitDestInternoRepository;
            _systemPlantillaRadicadoRepository = systemPlantillaRadicadoRepository;
            _registrarRepository = registrarRepository;
            _configuracionPlantillaService = configuracionPlantillaService;
            _solicitaParametrosRadicadosService = solicitaParametrosRadicadosService;
            _tipoDocEntranteRepository = tipoDocEntranteRepository;
            _validaCamposRadicacionService = validaCamposRadicacionService;
            _validaPreRegistroWorkflowService = validaPreRegistroWorkflowService;
            _solicitaDatosActividadInicioFlujoRepository = solicitaDatosActividadInicioFlujoRepository;
            _raRadEstadosModuloRadicacionRepository = raRadEstadosModuloRadicacionRepository;
            _currentUserService = currentUserService;
            _solicitaEstructuraRutaWorkflowService = solicitaEstructuraRutaWorkflowService;
            _solicitaExistenciaRadicadoRutaWorkflowService = solicitaExistenciaRadicadoRutaWorkflowService;
            _registroRadicadoTareaWorkflowRepository = registroRadicadoTareaWorkflowRepository;
            _usuarioWorkflowRepository = usuarioWorkflowRepository;
            _gruposWorkflowRepository = gruposWorkflowRepository;
            _logger = logger;
            _configuration = configuration;
            _identidadWorkflowRepository = identidadWorkflowRepository;
            _httpContextAccessor = httpContextAccessor;
        }

        /// <summary>
        /// Registra la radicación con el destinatario original y valida al actor como propietario inicial Workflow antes del alta.
        /// Conserva la modalidad backend, el radicador relacionado y el módulo técnico RADICACION para la auditoría Q07.
        /// </summary>
        /// <param name="request">Solicitud canonica de radicacion entrante recibida desde el contrato publico actual.</param>
        /// <param name="idUsuarioGestion">Usuario de gestion autenticado que origina la operacion.</param>
        /// <param name="defaultDbAlias">Alias de base de datos de Gestion Documental.</param>
        /// <param name="ipUsuario">IP del usuario para auditoria transaccional.</param>
        /// <param name="tipoModuloRadicacion">Tipo de modulo funcional de radicacion recibido por query string.</param>
        /// <returns>Respuesta AppResponses con radicado creado o error controlado de validacion/transaccion.</returns>
        public async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>> RegistrarRadicacionEntranteAsync(
            RegistrarRadicacionEntranteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias,
            string ipUsuario,
            int tipoModuloRadicacion)
        {
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }
            if (string.IsNullOrWhiteSpace(ipUsuario))
            {
                ipUsuario = "#IP no disponible";
            }
            if (tipoModuloRadicacion <= 0)
            {
                tipoModuloRadicacion = 1;
            }

            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return Validation("idUsuarioGestion", "Usuario de gestion no encontrado");
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation("Relacion_Id_Usuario_Radicacion", "Usuario radicador relacionado invalido");
                }

                var requestCanonico = CanonicalizarRequest(request);
                requestCanonico.tipoModuloRadicacion = tipoModuloRadicacion;
                if (requestCanonico.TipoRadicado.IdTipoRadicado <= 0)
                {
                    return Validation("IdTipoRadicado", "IdTipoRadicado requerido");
                }

                if (requestCanonico.Destinatario.id_Remit_Dest_Int <= 0)
                {
                    return Validation("id_Remit_Dest_Int", "Destinatario.id_Remit_Dest_Int requerido");
                }

                if (requestCanonico.Tipo_tramite.tipo_doc_entrante <= 0)
                {
                    return Validation("tipo_doc_entrante", "Tipo_tramite.tipo_doc_entrante requerido");
                }
                if (string.IsNullOrWhiteSpace(requestCanonico.Tipo_tramite.Descripcion))
                {
                    return Validation("Descripcion", "Tipo_tramite.Descripcion requerido");
                }

                var citaEstructuraTipoDoEntrante = await _tipoDocEntranteRepository.SolicitaEstructuraTipoDoEntrante(
                    requestCanonico.Tipo_tramite.tipo_doc_entrante,
                    defaultDbAlias);

                if (!citaEstructuraTipoDoEntrante.success || citaEstructuraTipoDoEntrante.data == null)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = citaEstructuraTipoDoEntrante.message,
                        errors = citaEstructuraTipoDoEntrante.errors,
                        data = null!
                    };
                }

                var parametrosBackendResult = await _solicitaParametrosRadicadosService.SolicitaParametrosRadicados(
                    requestCanonico.Destinatario.id_Remit_Dest_Int,
                    requestCanonico.Tipo_tramite.tipo_doc_entrante,
                    idUsuarioRadicacion,
                    defaultDbAlias);

                if (!parametrosBackendResult.success || parametrosBackendResult.data == null)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = parametrosBackendResult.message,
                        errors = parametrosBackendResult.errors,
                        data = null!
                    };
                }
                parametrosBackendResult.data.RemitDestInterno.IdRemitDestInterno = requestCanonico.Destinatario.id_Remit_Dest_Int;
                parametrosBackendResult.data.RemitDestInterno.Login_Usuario = usuarioGestion.data.Login_Usuario;

                var estructuraPlantilla = await _systemPlantillaRadicadoRepository
                    .SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);

                if (!estructuraPlantilla.success || estructuraPlantilla.data == null)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = estructuraPlantilla.message,
                        errors = estructuraPlantilla.errors,
                        data = null!
                    };
                }

                requestCanonico.IdPlantilla = estructuraPlantilla.data.id_Plantilla;

                var camposDinamicos = await _detallePlantillaRadicadoRepository
                    .SolicitaCamposDnamicos(requestCanonico.IdPlantilla, defaultDbAlias);

                if (!camposDinamicos.Success || camposDinamicos.Data == null)
                {
                    return Validation("IdPlantilla", $"No se pudo consultar detalle_plantilla_radicado para idPlantilla={requestCanonico.IdPlantilla}");
                }

                var validacionCampos = await _validaCamposRadicacionService.ValidaCamposRadicacionAsync(
                    defaultDbAlias,
                    requestCanonico,
                    camposDinamicos.Data);

                if (!validacionCampos.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = validacionCampos.message,
                        errors = validacionCampos.errors,
                        data = null!
                    };
                }

                var tipoRadicacionPlantilla = requestCanonico.TipoPlantillaRadicado?.IdTipoPlantillaRdicado ?? 0;
                if (tipoRadicacionPlantilla <= 0)
                {
                    return Validation("IdTipoPlantillaRdicado", "IdTipoPlantillaRdicado requerido");
                }

                var configuracionPlantilla = await _configuracionPlantillaService.SolicitaConfiguracionPlantillaAsync(
                    requestCanonico.IdPlantilla,
                    tipoRadicacionPlantilla,
                    defaultDbAlias);

                if (!configuracionPlantilla.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = configuracionPlantilla.message,
                        errors = configuracionPlantilla.errors,
                        data = null!
                    };
                }

                if (configuracionPlantilla.data == null)
                {
                    return Validation(
                        "Descripcion_tipo_radicacion",
                        $"No existe configuración de tipo de radicación para la plantilla {requestCanonico.IdPlantilla} y tipo {tipoRadicacionPlantilla}");
                }

                var descripcionTipoRadicacion = configuracionPlantilla.data.Descripcion_tipo_radicacion?.Trim();
                if (string.IsNullOrWhiteSpace(descripcionTipoRadicacion))
                {
                    return Validation("Descripcion_tipo_radicacion", "Descripcion_tipo_radicacion no configurada");
                }
                var moduloRegistro = AuditModuleCatalog.Radicacion;

                NormalizarFlujoWorkflowDesdeBackend(requestCanonico, citaEstructuraTipoDoEntrante.data);

                var actividadInicioFlujo = await ValidarActividadInicioFlujoAsync(requestCanonico);
                if (!actividadInicioFlujo.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = actividadInicioFlujo.message,
                        errors = actividadInicioFlujo.errors,
                        data = null!
                    };
                }

                var requiereWorkflowPorTipoEnvio = RequiereWorkflowPorTipoEnvio(citaEstructuraTipoDoEntrante.data);

                if (requiereWorkflowPorTipoEnvio
                    && requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow > 0
                    && actividadInicioFlujo.data == null)
                {
                    return Validation(
                        "RE_flujo_trabajo.id_tipo_flujo_workflow",
                        $"No existe actividad inicial configurada para el flujo workflow {requestCanonico.RE_flujo_trabajo.id_tipo_flujo_workflow}");
                }

                var workflowValidation = await ValidarPreRegistroWorkflowAsync(
                    requestCanonico,
                    defaultDbAlias,
                    citaEstructuraTipoDoEntrante.data);
                if (!workflowValidation.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = workflowValidation.message,
                        errors = workflowValidation.errors,
                        data = null!
                    };
                }
                var rutaWorkflowPreRegistro = workflowValidation.data?.RutaWorkflow;
                if (requiereWorkflowPorTipoEnvio
                    && (rutaWorkflowPreRegistro == null || rutaWorkflowPreRegistro.id_Ruta <= 0))
                {
                    return Validation(
                        "RutaWorkflow",
                        "No existe estructura workflow valida en la prevalidacion para continuar el registro");
                }

                var rutaWorkflowResult = await ValidarRutaWorkflowInternaAsync(requestCanonico, citaEstructuraTipoDoEntrante.data);
                if (!rutaWorkflowResult.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = rutaWorkflowResult.message,
                        errors = rutaWorkflowResult.errors,
                        data = null!
                    };
                }

                var validacionUsuarioWorkflow = await ValidarIdentidadWorkflowDelActorAsync(
                    usuarioGestion.data,
                    idUsuarioGestion,
                    requiereWorkflowPorTipoEnvio);
                if (validacionUsuarioWorkflow.ValidationResponse != null)
                {
                    return validacionUsuarioWorkflow.ValidationResponse;
                }

                var usuarioWorkflowInterno = validacionUsuarioWorkflow.UsuarioWorkflow;
                if (( requiereWorkflowPorTipoEnvio)
                    && (usuarioWorkflowInterno == null || usuarioWorkflowInterno.idU_suario <= 0))
                {
                    return Validation(
                        "UsuarioWorkflow",
                        "No existe usuario workflow interno valido para continuar el registro");
                }

                var validacionActividadRelacionadaGrupo = await ValidarGrupoActividadYRutaDelActorAsync(
                    citaEstructuraTipoDoEntrante.data,
                    usuarioWorkflowInterno,
                    rutaWorkflowPreRegistro?.id_Ruta ?? 0,
                    actividadInicioFlujo.data);
                if (validacionActividadRelacionadaGrupo.ValidationResponse != null)
                {
                    return validacionActividadRelacionadaGrupo.ValidationResponse;
                }

                var localGruposWorkflow = validacionActividadRelacionadaGrupo.GruposWorkflow;

                var e2eDumpResult = await DumpRadicacionEntranteE2ERequestAsync(
                    requestCanonico,
                    idUsuarioGestion,
                    idUsuarioRadicacion,
                    defaultDbAlias,
                    ipUsuario,
                    moduloRegistro,
                    estructuraPlantilla.data,
                    camposDinamicos.Data,
                    parametrosBackendResult.data,
                    citaEstructuraTipoDoEntrante.data);
                if (e2eDumpResult != null)
                {
                    return e2eDumpResult;
                }

                var registroResult = await _registrarRepository.RegistrarRadicacionEntranteAsync(
                    requestCanonico,
                    idUsuarioRadicacion,
                    idUsuarioGestion,
                    defaultDbAlias,
                    ipUsuario,
                    requestCanonico.tipoModuloRadicacion,
                    moduloRegistro,
                    estructuraPlantilla.data,
                    camposDinamicos.Data,
                    parametrosBackendResult.data,
                    citaEstructuraTipoDoEntrante.data);

                var returnRegistraRadicacion = registroResult.data?.ReturnRegistraRadicacion;
                if (registroResult.success
                    && registroResult.data != null
                    && (returnRegistraRadicacion == null
                        || string.IsNullOrWhiteSpace(returnRegistraRadicacion.ConsecutivoRadicado)
                        || returnRegistraRadicacion.IdRadicado <= 0
                        || returnRegistraRadicacion.IdEstadoRadicado <= 0))
                {
                    registroResult.data.ReturnRegistraRadicacion = new ReturnRegistraRadicacionDto
                    {
                        ConsecutivoRadicado = string.IsNullOrWhiteSpace(returnRegistraRadicacion?.ConsecutivoRadicado)
                            ? registroResult.data.ConsecutivoRadicado
                            : returnRegistraRadicacion.ConsecutivoRadicado,
                        IdRadicado = returnRegistraRadicacion?.IdRadicado > 0
                            ? returnRegistraRadicacion.IdRadicado
                            : ResolveIdRadicadoFromMetadata(registroResult.data.MetadataOperativa),
                        IdEstadoRadicado = returnRegistraRadicacion?.IdEstadoRadicado > 0
                            ? returnRegistraRadicacion.IdEstadoRadicado
                            : ResolveIdEstadoRadicadoFromMetadata(registroResult.data.MetadataOperativa)
                    };
                }

                var existenciaWorkflowResult = new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = true,
                    message = string.Empty,
                    errors = [],
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto()
                };

                if (registroResult.success && registroResult.data != null)
                {
                    var workflowLookupResult = await ConsultarExistenciaRadicadoRutaWorkflowAsync(
                        requestCanonico,
                        citaEstructuraTipoDoEntrante.data,
                        workflowValidation.data,
                        registroResult.data);

                    if (workflowLookupResult is not null)
                    {
                        existenciaWorkflowResult = workflowLookupResult;
                    }
                }

                if (registroResult.success
                    && registroResult.data != null
                    && !existenciaWorkflowResult.success)
                {
                    return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                    {
                        success = false,
                        message = existenciaWorkflowResult.message,
                        errors = existenciaWorkflowResult.errors,
                        data = null!
                    };
                }

                var localRegistroTareaWorkflowResultDto = new RegistroTareaWorkflowResultDto();

                if (registroResult.success
                    && registroResult.data != null
                    && RequiereWorkflowPorTipoEnvio(citaEstructuraTipoDoEntrante.data)
                    && workflowValidation.data != null
                    && PuedeRegistrarTareaWorkflow(requestCanonico, actividadInicioFlujo.data)
                    && usuarioWorkflowInterno != null
                    && localGruposWorkflow != null
                    && (existenciaWorkflowResult.data?.IdTareaWorkflow ?? 0) == 0)
                {
                    var registroTareaWorkflowResult = await RegistrarTareaWorkflowInternaAsync(
                        requestCanonico,
                        citaEstructuraTipoDoEntrante.data,
                        workflowValidation.data,
                        actividadInicioFlujo.data,
                        usuarioWorkflowInterno,
                        localGruposWorkflow);

                    if (!registroTareaWorkflowResult.success)
                    {
                        return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                        {
                            success = false,
                            message = registroTareaWorkflowResult.message,
                            errors = registroTareaWorkflowResult.errors,
                            data = null!
                        };
                    }

                    if (registroTareaWorkflowResult.data == null
                        || registroTareaWorkflowResult.data.idTareaWorkflow <= 0)
                    {
                        return Validation(
                            "RegistroTareaWorkflowResultDto",
                            "No se pudo registrar la tarea workflow para continuar el proceso");
                    }

                    localRegistroTareaWorkflowResultDto = registroTareaWorkflowResult.data;
                }

                if (registroResult.success
                    && registroResult.data != null
                    && localRegistroTareaWorkflowResultDto != null
                    && localRegistroTareaWorkflowResultDto.idTareaWorkflow > 0)
                {
                    var actualizacionEstadoModulo = await ActualizaEstadoModuloRadicacionAsync(
                        registroResult.data,
                        localRegistroTareaWorkflowResultDto,
                        workflowValidation.data!);
                    if (!actualizacionEstadoModulo.success)
                    {
                        return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                        {
                            success = false,
                            message = actualizacionEstadoModulo.message,
                            errors = actualizacionEstadoModulo.errors,
                            data = null!
                        };
                    }

                    if (!actualizacionEstadoModulo.data)
                    {
                        return Validation(
                            "IdEstadoRadicado",
                            "No se pudo actualizar el estado del modulo de radicacion despues de registrar la tarea workflow");
                    }
                }

                return registroResult;
            }
            catch (Exception ex)
            {
                return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = "Error al registrar radicacion entrante",
                    errors =
                    [
                        new AppError
                        {
                            Field = "RegistrarRadicacionEntranteAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private async Task<AppResponses<SolicitaDatosActividadInicioFlujo?>> ValidarActividadInicioFlujoAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico)
        {
            try
            {
                var idTipoFlujoWorkflow = requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0;
                if (idTipoFlujoWorkflow <= 0)
                {
                    return new AppResponses<SolicitaDatosActividadInicioFlujo?>
                    {
                        success = true,
                        message = "Workflow no aplica",
                        data = null,
                        errors = []
                    };
                }

                var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return ValidationActividadInicio(
                        "defaulaliaswf",
                        "Claim defaulaliaswf requerido para consultar actividad inicial workflow");
                }

                var actividadInicioFlujoResult = await _solicitaDatosActividadInicioFlujoRepository
                    .SolicitaDatosActividadInicioFlujoAsync(idTipoFlujoWorkflow, defaultDbAliasWorkflow);

                if (!actividadInicioFlujoResult.success)
                {
                    return new AppResponses<SolicitaDatosActividadInicioFlujo?>
                    {
                        success = false,
                        message = actividadInicioFlujoResult.message,
                        errors = actividadInicioFlujoResult.errors,
                        data = null
                    };
                }

                if (actividadInicioFlujoResult.data == null
                    || actividadInicioFlujoResult.data.IdRegistroActividadFlujoTrabajo <= 0
                    || actividadInicioFlujoResult.data.IdActividadFlujoTrabajo <= 0)
                {
                    return new AppResponses<SolicitaDatosActividadInicioFlujo?>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = null,
                        errors = []
                    };
                }

                return new AppResponses<SolicitaDatosActividadInicioFlujo?>
                {
                    success = true,
                    message = actividadInicioFlujoResult.message,
                    errors = actividadInicioFlujoResult.errors,
                    data = actividadInicioFlujoResult.data
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<SolicitaDatosActividadInicioFlujo?>
                {
                    success = false,
                    message = "Error al validar actividad inicial workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ValidarActividadInicioFlujoAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null
                };
            }
        }

        private async Task<AppResponses<ValidaPreRegistroWorkflowResultDto?>> ValidarPreRegistroWorkflowAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            string defaultDbAlias,
            TipoDocEntrante tipoDocEntrante)
        {
            if (!RequiereWorkflowPorTipoEnvio(tipoDocEntrante))
            {
                return new AppResponses<ValidaPreRegistroWorkflowResultDto?>
                {
                    success = true,
                    message = "Workflow no aplica",
                    errors = [],
                    data = null
                };
            }

            var workflowValidation = await _validaPreRegistroWorkflowService.ValidaPreRegistroWorkflowAsync(
                requestCanonico,
                defaultDbAlias,
                tipoDocEntrante);

            if (workflowValidation.success)
            {
                return new AppResponses<ValidaPreRegistroWorkflowResultDto?>
                {
                    success = true,
                    message = workflowValidation.message,
                    errors = workflowValidation.errors,
                    data = workflowValidation.data
                };
            }

            return new AppResponses<ValidaPreRegistroWorkflowResultDto?>
            {
                success = false,
                message = workflowValidation.message,
                errors = workflowValidation.errors,
                data = null
            };
        }

        private async Task<AppResponses<SolicitaEstructuraRutaWorkflowDto?>> ValidarRutaWorkflowInternaAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante tipoDocEntrante)
        {
            try
            {
                if (RequiereWorkflowPorTipoEnvio(tipoDocEntrante))
                {
                    return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                    {
                        success = true,
                        message = "Workflow no aplica",
                        data = null,
                        errors = []
                    };
                }

                if (_solicitaEstructuraRutaWorkflowService == null)
                {
                    return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                    {
                        success = false,
                        message = "Servicio SolicitaEstructuraRutaWorkflow requerido para consultar ruta workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "SolicitaEstructuraRutaWorkflowAsync",
                                Message = "Servicio no registrado para consultar ruta workflow",
                                Type = "Dependency"
                            }
                        ],
                        data = null
                    };
                }

                var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                    {
                        success = false,
                        message = "Claim defaulaliaswf requerido para consultar ruta workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "defaulaliaswf",
                                Message = "Claim defaulaliaswf requerido para consultar ruta workflow",
                                Type = "Validation"
                            }
                        ],
                        data = null
                    };
                }

                var rutasWorkflowResult = await _solicitaEstructuraRutaWorkflowService
                    .SolicitaEstructuraRutaWorkflowAsync(defaultDbAliasWorkflow);

                if (!rutasWorkflowResult.success)
                {
                    return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                    {
                        success = false,
                        message = rutasWorkflowResult.message,
                        errors = rutasWorkflowResult.errors,
                        data = null
                    };
                }

                var rutaActiva = rutasWorkflowResult.data?.FirstOrDefault(r => r.id_Ruta > 0);
                if (rutaActiva == null)
                {
                    return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                    {
                        success = false,
                        message = "No existe estructura workflow activa valida",
                        errors =
                        [
                            new AppError
                            {
                                Field = "rutas_workflow",
                                Message = "No existe estructura workflow activa valida",
                                Type = "Validation"
                            }
                        ],
                        data = null
                    };
                }

                return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                {
                    success = true,
                    message = rutasWorkflowResult.message,
                    errors = rutasWorkflowResult.errors,
                    data = rutaActiva
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<SolicitaEstructuraRutaWorkflowDto?>
                {
                    success = false,
                    message = "Error al validar ruta workflow interna",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ValidarRutaWorkflowInternaAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null
                };
            }
        }

        /// <summary>Resuelve una identidad única del actor de Gestión y contrasta sus relaciones y habilitación sin consultar al destinatario.</summary>
        /// <param name="actorGestion">Estructura del actor ya consultada durante el alta.</param>
        /// <param name="idUsuarioGestion">Identificador de Gestión validado por la frontera autenticada.</param>
        /// <param name="requiereWorkflow">Indica si la modalidad backend requiere preparar una tarea.</param>
        /// <returns>Cuenta Workflow del actor o fallo controlado previo a cualquier escritura; sin cuenta cuando no aplica Workflow.</returns>
        private async Task<UsuarioWorkflowInternoValidationResult> ValidarIdentidadWorkflowDelActorAsync(
            RemitDestInterno actorGestion, int idUsuarioGestion, bool requiereWorkflow)
        {
            if (!requiereWorkflow) return UsuarioWorkflowInternoValidationResult.Success(null);
            try
            {
                if (actorGestion.Relacion_Workflow <= 0)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("ACTOR_SIN_RELACION", "resolver-identidad-actor"));
                var aliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf")?.Trim();
                if (string.IsNullOrWhiteSpace(aliasWorkflow))
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("ALIAS_REQUERIDO", "resolver-identidad-actor"));
                if (_identidadWorkflowRepository == null || _usuarioWorkflowRepository == null)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("DEPENDENCIA_NO_CONFIGURADA", "resolver-identidad-actor"));

                // Misma consulta por Relacion_Gestion y límite 2 que la autorización posterior.
                var identidades = await _identidadWorkflowRepository.FindByManagementUserAsync(idUsuarioGestion, aliasWorkflow, CancellationToken.None);
                if (identidades.Count == 0)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("IDENTIDAD_AUSENTE", "resolver-identidad-actor"));
                if (identidades.Count != 1)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("IDENTIDAD_AMBIGUA", "resolver-identidad-actor"));
                var identidad = identidades[0];
                if (identidad.WorkflowUserId != actorGestion.Relacion_Workflow)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("RELACION_CRUZADA", "resolver-identidad-actor"));

                var diagnostico = new DatabaseOperationDiagnostics();
                var resultado = await _usuarioWorkflowRepository.SolicitaEstructuraIdUsuarioWorkflowId(identidad.WorkflowUserId, aliasWorkflow, diagnostico);
                if (diagnostico.Failed)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "consultar-cuenta-actor", new DatabaseOperationDiagnosticException(diagnostico)));
                if (!resultado.Success)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "consultar-cuenta-actor"));
                var cuenta = resultado.Data;
                if (cuenta == null || cuenta.idU_suario <= 0)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("IDENTIDAD_AUSENTE", "consultar-cuenta-actor"));
                if (cuenta.idU_suario != identidad.WorkflowUserId || cuenta.Relacion_Gestion != idUsuarioGestion
                    || cuenta.Grupos_Workflow_Id_Grupo != identidad.WorkflowGroupId
                    || cuenta.Grupos_Workflow_Rutas_Workflow_id_Ruta != identidad.WorkflowRouteId)
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("RELACION_CRUZADA", "consultar-cuenta-actor"));
                if (cuenta.ESTADO_USUARIO != 1 || (cuenta.fecha_limite_acceso.HasValue && cuenta.fecha_limite_acceso.Value.Date < DateTime.Now.Date))
                    return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("CUENTA_NO_HABILITADA", "consultar-cuenta-actor"));
                return UsuarioWorkflowInternoValidationResult.Success(cuenta);
            }
            catch (Exception causa)
            {
                return UsuarioWorkflowInternoValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "resolver-identidad-actor", causa));
            }
        }

        /// <summary>Comprueba que grupo y actividad del actor pertenecen a la ruta backend habilitada y que el flujo no prescribe otro propietario.</summary>
        /// <param name="tipoDocumento">Configuración canónica del trámite y su modalidad de envío.</param>
        /// <param name="actorWorkflow">Cuenta Workflow validada del actor; ausente si no aplica Workflow.</param>
        /// <param name="idRutaBackend">Ruta resuelta por la prevalidación del trámite.</param>
        /// <param name="actividadInicioFlujo">Configuración inicial de flujo, conservada sin sustituir su usuario específico.</param>
        /// <returns>Grupo con actividad inicial válida o fallo controlado previo al alta; sin grupo cuando no aplica Workflow.</returns>
        private async Task<GruposWorkflowValidationResult> ValidarGrupoActividadYRutaDelActorAsync(
            TipoDocEntrante tipoDocumento, UsuarioWorkflow? actorWorkflow, int idRutaBackend,
            SolicitaDatosActividadInicioFlujo? actividadInicioFlujo)
        {
            if (!RequiereWorkflowPorTipoEnvio(tipoDocumento)) return GruposWorkflowValidationResult.Success(null);
            try
            {
                if (actorWorkflow == null || actorWorkflow.Grupos_Workflow_Id_Grupo <= 0)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("GRUPO_ACTIVIDAD_INVALIDOS", "validar-grupo-actividad-ruta"));
                if (idRutaBackend <= 0 || actorWorkflow.Grupos_Workflow_Rutas_Workflow_id_Ruta != idRutaBackend)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("RUTA_INCOMPATIBLE", "validar-grupo-actividad-ruta"));
                if (actividadInicioFlujo?.IdUsuarioWorkflowFlujoTrabajo is > 0
                    && actividadInicioFlujo.IdUsuarioWorkflowFlujoTrabajo != actorWorkflow.idU_suario)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("PROPIETARIO_FLUJO_INCOMPATIBLE", "validar-grupo-actividad-ruta"));
                if (_gruposWorkflowRepository == null)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("DEPENDENCIA_NO_CONFIGURADA", "validar-grupo-actividad-ruta"));
                var aliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf")?.Trim();
                if (string.IsNullOrWhiteSpace(aliasWorkflow))
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("ALIAS_REQUERIDO", "validar-grupo-actividad-ruta"));
                var diagnostico = new DatabaseOperationDiagnostics();
                var resultado = await _gruposWorkflowRepository.ConsultarGrupoConActividadEnRutaHabilitadaAsync(
                    actorWorkflow.Grupos_Workflow_Id_Grupo, idRutaBackend, aliasWorkflow, diagnostico);
                if (diagnostico.Failed)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "validar-grupo-actividad-ruta", new DatabaseOperationDiagnosticException(diagnostico)));
                if (!resultado.Success)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "validar-grupo-actividad-ruta"));
                var grupo = resultado.Data;
                if (grupo == null || grupo.Id_Grupo != actorWorkflow.Grupos_Workflow_Id_Grupo
                    || grupo.Rutas_Workflow_id_Ruta != idRutaBackend || grupo.Estado_Grupo != 1 || grupo.id_Actividad <= 0)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("GRUPO_ACTIVIDAD_INVALIDOS", "validar-grupo-actividad-ruta"));
                return GruposWorkflowValidationResult.Success(grupo);
            }
            catch (Exception causa)
            {
                return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("CONSULTA_FALLIDA", "validar-grupo-actividad-ruta", causa));
            }
        }

        /// <summary>Proyecta un fallo de preparación del propietario en respuesta y log correlacionados, conservando solamente diagnóstico permitido.</summary>
        /// <param name="motivo">Clave controlada del catálogo de preparación inicial.</param>
        /// <param name="operacion">Operación interna que no pudo completarse.</param>
        /// <param name="causa">Cadena interna opcional del fallo de dependencia; nunca se serializa ni registra cruda.</param>
        /// <returns>Respuesta fallida con código funcional, diagnóstico seguro y correlación HTTP.</returns>
        private AppResponses<RegistrarRadicacionEntranteResponseDto> CrearFalloPropietarioInicial(
            string motivo, string operacion, Exception? causa = null)
        {
            var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var respuesta = PropietarioInicialRadicacionErrors.CrearRespuestaFalloPropietarioInicial(motivo, operacion, requestId, causa);
            _logger?.LogWarning("Radicacion propietario inicial RequestId={RequestId} Stage={Stage} Operation={Operation} ErrorCode={ErrorCode} MetaStatus={MetaStatus} DurationMs={DurationMs} UsuarioId={UsuarioId}",
                requestId, respuesta.meta!.Metadata!["Stage"], respuesta.meta.Metadata["Operation"],
                ((AppError)respuesta.errors![0]).Code, respuesta.meta.Status, _relojPreparacion.ElapsedMilliseconds, _currentUserService.UsuarioIdInt);
            return respuesta;
        }

        private static bool RequiereWorkflowPorTipoEnvio(TipoDocEntrante citaEstructuraTipoDoEntrante)
        {
            return citaEstructuraTipoDoEntrante.util_tipo_modulo_envio == 2;
        }

        private static void NormalizarFlujoWorkflowDesdeBackend(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante citaEstructuraTipoDoEntrante)
        {
            if (!RequiereWorkflowPorTipoEnvio(citaEstructuraTipoDoEntrante))
            {
                return;
            }

            if ((requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0) > 0)
            {
                return;
            }

            var idFlujoBackend = citaEstructuraTipoDoEntrante.ID_WF_FLUJOS_TRABAJO.GetValueOrDefault();
            if (idFlujoBackend <= 0)
            {
                return;
            }

            requestCanonico.RE_flujo_trabajo ??= new FlujoTrabajoRadicacionDto();
            requestCanonico.RE_flujo_trabajo.id_tipo_flujo_workflow = idFlujoBackend;
        }

        private static bool PuedeRegistrarTareaWorkflow(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            SolicitaDatosActividadInicioFlujo? actividadInicioFlujo)
        {
            var idFlujoTrabajo = requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0;
            return idFlujoTrabajo <= 0 || actividadInicioFlujo != null;
        }

        private async Task<AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>?> ConsultarExistenciaRadicadoRutaWorkflowAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante tipoDocEntrante,
            ValidaPreRegistroWorkflowResultDto? workflowValidation,
            RegistrarRadicacionEntranteResponseDto registroResult)
        {
            if (!RequiereWorkflowPorTipoEnvio(tipoDocEntrante) || workflowValidation == null)
            {
                return null;
            }

            if (_solicitaExistenciaRadicadoRutaWorkflowService == null)
            {
                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = false,
                    message = "Servicio SolicitaExistenciaRadicadoRutaWorkflow requerido para consultar existencia workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "SolicitaExistenciaRadicadoRutaWorkflowAsync",
                            Message = "Servicio no registrado para consultar existencia workflow",
                            Type = "Dependency"
                        }
                    ],
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto()
                };
            }

            var consecutivoRadicado = registroResult.ReturnRegistraRadicacion?.ConsecutivoRadicado;
            if (string.IsNullOrWhiteSpace(consecutivoRadicado))
            {
                consecutivoRadicado = registroResult.ConsecutivoRadicado;
            }
            if (string.IsNullOrWhiteSpace(consecutivoRadicado))
            {
                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = false,
                    message = "ConsecutivoRadicado requerido para consultar existencia workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ConsecutivoRadicado",
                            Message = "ConsecutivoRadicado requerido para consultar existencia workflow",
                            Type = "Validation"
                        }
                    ],
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto()
                };
            }

            if (string.IsNullOrWhiteSpace(workflowValidation.NombreRuta))
            {
                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = false,
                    message = "NombreRuta requerido para consultar existencia workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "NombreRuta",
                            Message = "NombreRuta requerido para consultar existencia workflow",
                            Type = "Validation"
                        }
                    ],
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto()
                };
            }

            var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = false,
                    message = "Claim defaulaliaswf requerido para consultar existencia workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "defaulaliaswf",
                            Message = "Claim defaulaliaswf requerido para consultar existencia workflow",
                            Type = "Validation"
                        }
                    ],
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto()
                };
            }

            var existenciaWorkflowResult = await _solicitaExistenciaRadicadoRutaWorkflowService
                .SolicitaExistenciaRadicadoRutaWorkflowAsync(
                    consecutivoRadicado,
                    workflowValidation.NombreRuta,
                    defaultDbAliasWorkflow);

            if (existenciaWorkflowResult.success && existenciaWorkflowResult.data == null)
            {
                existenciaWorkflowResult.data = new SolicitaExistenciaRadicadoRutaWorkflowDto();
            }

            return existenciaWorkflowResult;
        }

        private async Task<AppResponses<RegistroTareaWorkflowResultDto>> RegistrarTareaWorkflowInternaAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante tipoDocEntrante,
            ValidaPreRegistroWorkflowResultDto workflowValidation,
            SolicitaDatosActividadInicioFlujo? actividadInicioFlujo,
            UsuarioWorkflow usuarioWorkflowInterno,
            GruposWorkflow gruposWorkflow)
        {
            try
            {
                if (_registroRadicadoTareaWorkflowRepository == null)
                {
                    return new AppResponses<RegistroTareaWorkflowResultDto>
                    {
                        success = false,
                        message = "Repositorio RegistrarTareaWorkflowAsync requerido para registrar tarea workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "RegistrarTareaWorkflowAsync",
                                Message = "Repositorio no registrado para registrar tarea workflow",
                                Type = "Dependency"
                            }
                        ],
                        data = null
                    };
                }

                var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
                if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
                {
                    return new AppResponses<RegistroTareaWorkflowResultDto>
                    {
                        success = false,
                        message = "Claim defaulaliaswf requerido para registrar tarea workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "defaulaliaswf",
                                Message = "Claim defaulaliaswf requerido para registrar tarea workflow",
                                Type = "Validation"
                            }
                        ],
                        data = null
                    };
                }

                var rutaWorkflow = workflowValidation.RutaWorkflow;
                if (rutaWorkflow == null || rutaWorkflow.id_Ruta <= 0 || string.IsNullOrWhiteSpace(rutaWorkflow.Nombre_Ruta))
                {
                    return new AppResponses<RegistroTareaWorkflowResultDto>
                    {
                        success = false,
                        message = "Ruta workflow requerida para registrar tarea workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "RutaWorkflow",
                                Message = "Ruta workflow requerida para registrar tarea workflow",
                                Type = "Validation"
                            }
                        ],
                        data = null
                    };
                }

                var idFlujoTrabajo = requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0;
                if (idFlujoTrabajo > 0 && actividadInicioFlujo == null)
                {
                    return new AppResponses<RegistroTareaWorkflowResultDto>
                    {
                        success = false,
                        message = "Actividad inicio flujo requerida para registrar tarea workflow",
                        errors =
                        [
                            new AppError
                            {
                                Field = "SolicitaDatosActividadInicioFlujo",
                                Message = "Actividad inicio flujo requerida para registrar tarea workflow",
                                Type = "Validation"
                            }
                        ],
                        data = null
                    };
                }

                var idActividadFlujoTrabajo = idFlujoTrabajo > 0 ? actividadInicioFlujo!.IdActividadFlujoTrabajo : 0;
                var idUsuarioWorkflowFlujoTrabajo = idFlujoTrabajo > 0 ? actividadInicioFlujo!.IdUsuarioWorkflowFlujoTrabajo : 0;

                return await _registroRadicadoTareaWorkflowRepository.RegistrarTareaWorkflowAsync(
                    rutaWorkflow.id_Ruta,
                    rutaWorkflow.Nombre_Ruta,
                    tipoDocEntrante.codigo_gabinete_workflow,
                    null,
                    gruposWorkflow.id_Actividad,
                    usuarioWorkflowInterno.idU_suario,
                    idFlujoTrabajo,
                    idActividadFlujoTrabajo,
                    idUsuarioWorkflowFlujoTrabajo,
                    0,
                    tipoDocEntrante.activo_modulo_respuesta,
                    0,
                    workflowValidation.Relaciones,
                    DateTime.Now,
                    defaultDbAliasWorkflow);
            }
            catch (Exception ex)
            {
                return new AppResponses<RegistroTareaWorkflowResultDto>
                {
                    success = false,
                    message = "Error al registrar tarea workflow interna",
                    errors =
                    [
                        new AppError
                        {
                            Field = "RegistrarTareaWorkflowInternaAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null
                };
            }
        }

        private async Task<AppResponses<bool>> ActualizaEstadoModuloRadicacionAsync(
            RegistrarRadicacionEntranteResponseDto registroResult,
            RegistroTareaWorkflowResultDto registroTareaWorkflowResult,
            ValidaPreRegistroWorkflowResultDto workflowValidation)
        {
            try
            {
                if (_raRadEstadosModuloRadicacionRepository == null)
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "Repositorio ActualizaEstadoModuloRadicacio requerido para actualizar estado del modulo de radicacion",
                        errors =
                        [
                            new AppError
                            {
                                Field = "ActualizaEstadoModuloRadicacio",
                                Message = "Repositorio no registrado para actualizar estado del modulo de radicacion",
                                Type = "Dependency"
                            }
                        ],
                        data = false
                    };
                }

                var idEstadoRadicado = registroResult.ReturnRegistraRadicacion?.IdEstadoRadicado ?? 0;
                if (idEstadoRadicado <= 0)
                {
                    idEstadoRadicado = ResolveIdEstadoRadicadoFromMetadata(registroResult.MetadataOperativa);
                }

                if (idEstadoRadicado <= 0)
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "IdEstadoRadicado requerido para actualizar estado del modulo de radicacion",
                        errors =
                        [
                            new AppError
                            {
                                Field = "IdEstadoRadicado",
                                Message = "IdEstadoRadicado requerido para actualizar estado del modulo de radicacion",
                                Type = "Validation"
                            }
                        ],
                        data = false
                    };
                }

                if (registroTareaWorkflowResult == null || registroTareaWorkflowResult.idTareaWorkflow <= 0)
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "IdTareaWorkflow requerido para actualizar estado del modulo de radicacion",
                        errors =
                        [
                            new AppError
                            {
                                Field = "IdTareaWorkflow",
                                Message = "IdTareaWorkflow requerido para actualizar estado del modulo de radicacion",
                                Type = "Validation"
                            }
                        ],
                        data = false
                    };
                }

                var idRutaWorkflow = workflowValidation?.RutaWorkflow?.id_Ruta ?? 0;
                if (idRutaWorkflow <= 0)
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "IdRutaWorkflow requerido para vincular Radicacion y Workflow",
                        errors = [new AppError { Field = "IdRutaWorkflow", Message = "IdRutaWorkflow requerido", Type = "Validation" }],
                        data = false
                    };
                }

                var radicado = registroResult.ReturnRegistraRadicacion?.ConsecutivoRadicado;
                if (string.IsNullOrWhiteSpace(radicado))
                    radicado = registroResult.ConsecutivoRadicado;
                if (string.IsNullOrWhiteSpace(radicado))
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "ConsecutivoRadicado requerido para vincular Radicacion y Workflow",
                        errors = [new AppError { Field = "ConsecutivoRadicado", Message = "ConsecutivoRadicado requerido", Type = "Validation" }],
                        data = false
                    };
                }

                var defaultDbAlias = _currentUserService.GetClaimValue("defaulalias");
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = "Claim defaulalias requerido para actualizar estado del modulo de radicacion",
                        errors =
                        [
                            new AppError
                            {
                                Field = "defaulalias",
                                Message = "Claim defaulalias requerido para actualizar estado del modulo de radicacion",
                                Type = "Validation"
                            }
                        ],
                        data = false
                    };
                }

                return await _raRadEstadosModuloRadicacionRepository.ActualizaVinculosWorkflowRadicacion(
                    defaultDbAlias,
                    idEstadoRadicado,
                    radicado,
                    0,
                    idRutaWorkflow,
                    registroTareaWorkflowResult.idTareaWorkflow);
            }
            catch (Exception ex)
            {
                return new AppResponses<bool>
                {
                    success = false,
                    message = "Error al actualizar estado del modulo de radicacion",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ActualizaEstadoModuloRadicacionAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = false
                };
            }
        }

        private sealed class UsuarioWorkflowInternoValidationResult
        {
            public AppResponses<RegistrarRadicacionEntranteResponseDto>? ValidationResponse { get; init; }
            public UsuarioWorkflow? UsuarioWorkflow { get; init; }

            public static UsuarioWorkflowInternoValidationResult Success(UsuarioWorkflow? usuarioWorkflow) => new()
            {
                UsuarioWorkflow = usuarioWorkflow
            };

            public static UsuarioWorkflowInternoValidationResult Failure(AppResponses<RegistrarRadicacionEntranteResponseDto> response) => new()
            {
                ValidationResponse = response
            };
        }

        private sealed class GruposWorkflowValidationResult
        {
            public AppResponses<RegistrarRadicacionEntranteResponseDto>? ValidationResponse { get; init; }
            public GruposWorkflow? GruposWorkflow { get; init; }

            public static GruposWorkflowValidationResult Success(GruposWorkflow? gruposWorkflow) => new()
            {
                GruposWorkflow = gruposWorkflow
            };

            public static GruposWorkflowValidationResult Failure(AppResponses<RegistrarRadicacionEntranteResponseDto> response) => new()
            {
                ValidationResponse = response
            };
        }

        private static AppResponses<RegistrarRadicacionEntranteResponseDto> Validation(string field, string message)
        {
            return new AppResponses<RegistrarRadicacionEntranteResponseDto>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = null!
            };
        }

        private static int ResolveIdRadicadoFromMetadata(Dictionary<string, object?>? metadataOperativa)
        {
            if (metadataOperativa == null)
            {
                return 0;
            }

            if (!metadataOperativa.TryGetValue("idRadicado", out var rawValue) || rawValue == null)
            {
                return 0;
            }

            return rawValue switch
            {
                int intValue => intValue,
                long longValue when longValue <= int.MaxValue && longValue >= int.MinValue => (int)longValue,
                short shortValue => shortValue,
                byte byteValue => byteValue,
                string stringValue when int.TryParse(stringValue, out var parsedValue) => parsedValue,
                _ => 0
            };
        }

        private static int ResolveIdEstadoRadicadoFromMetadata(Dictionary<string, object?>? metadataOperativa)
        {
            if (metadataOperativa == null)
            {
                return 0;
            }

            if (!metadataOperativa.TryGetValue("idEstadoRadicado", out var rawValue) || rawValue == null)
            {
                return 0;
            }

            return rawValue switch
            {
                int intValue => intValue,
                long longValue when longValue <= int.MaxValue && longValue >= int.MinValue => (int)longValue,
                short shortValue => shortValue,
                byte byteValue => byteValue,
                string stringValue when int.TryParse(stringValue, out var parsedValue) => parsedValue,
                _ => 0
            };
        }

        private static AppResponses<SolicitaDatosActividadInicioFlujo?> ValidationActividadInicio(string field, string message)
        {
            return new AppResponses<SolicitaDatosActividadInicioFlujo?>
            {
                success = false,
                message = message,
                errors =
                [
                    new AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = null
            };
        }

        private async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>?> DumpRadicacionEntranteE2ERequestAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            int idUsuarioGestion,
            int idUsuarioRadicacion,
            string defaultDbAlias,
            string ipUsuario,
            string moduloRegistro,
            object? estructuraPlantilla,
            object? camposDinamicos,
            object? parametrosBackend,
            object? tipoDocumentoEntrante)
        {
            if (!IsDevelopmentRuntime())
            {
                return null;
            }

            var enabled = _configuration?.GetValue<bool>("Radicacion:E2ERequestDump:Enabled") ?? false;
            if (!enabled)
            {
                return null;
            }

            var dumpDir = _configuration?["Radicacion:E2ERequestDump:Directory"];
            if (string.IsNullOrWhiteSpace(dumpDir))
            {
                dumpDir = Environment.GetEnvironmentVariable("DOCUARCHI_RADICACION_E2E_DUMP_DIR");
            }

            if (string.IsNullOrWhiteSpace(dumpDir))
            {
                return Validation(
                    "Radicacion:E2ERequestDump:Directory",
                    "Captura E2E activa, pero no se configuro el directorio de salida. No se ejecuto la radicacion.");
            }

            try
            {
                Directory.CreateDirectory(dumpDir);

                var payload = new
                {
                    capturedAt = DateTimeOffset.Now,
                    service = nameof(RegistrarRadicacionEntranteService),
                    method = nameof(RegistrarRadicacionEntranteAsync),
                    call = new
                    {
                        idUsuarioGestion,
                        idUsuarioRadicacion,
                        defaultDbAlias,
                        ipUsuario,
                        tipoModuloRadicacion = requestCanonico.tipoModuloRadicacion,
                        moduloRegistro
                    },
                    request = requestCanonico,
                    repositoryCall = new
                    {
                        repository = nameof(_registrarRepository),
                        method = nameof(_registrarRepository.RegistrarRadicacionEntranteAsync),
                        parameters = new
                        {
                            requestCanonico,
                            idUsuarioRadicacion,
                            idUsuarioGestion,
                            defaultDbAlias,
                            ipUsuario,
                            tipoModuloRadicacion = requestCanonico.tipoModuloRadicacion,
                            moduloRegistro,
                            estructuraPlantilla,
                            camposDinamicos,
                            parametrosBackend,
                            tipoDocumentoEntrante
                        }
                    }
                };

                var timestamp = DateTimeOffset.Now.ToString("yyyyMMdd-HHmmss-fff");
                var filePath = Path.Combine(dumpDir, $"radicacion-entrante-e2e-{timestamp}.json");
                var json = JsonSerializer.Serialize(payload, E2EDumpJsonOptions);

                await File.WriteAllTextAsync(filePath, json);
                _logger?.LogInformation("Radicacion entrante E2E request dump generado en {FilePath}", filePath);

                return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = $"Captura E2E generada en {filePath}. Radicacion real omitida por configuracion de desarrollo.",
                    errors =
                    [
                        new AppError
                        {
                            Field = "Radicacion:E2ERequestDump:Enabled",
                            Message = "Modo captura E2E activo. No se ejecuto la radicacion real.",
                            Type = "E2ERequestDump"
                        }
                    ],
                    data = null!
                };
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "No se pudo generar el dump E2E de radicacion entrante.");

                return new AppResponses<RegistrarRadicacionEntranteResponseDto>
                {
                    success = false,
                    message = "No se pudo generar el dump E2E de radicacion entrante. No se ejecuto la radicacion real.",
                    errors =
                    [
                        new AppError
                        {
                            Field = "Radicacion:E2ERequestDump",
                            Message = ex.Message,
                            Type = "E2ERequestDump"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static bool IsDevelopmentRuntime()
        {
            var environmentName = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT")
                ?? Environment.GetEnvironmentVariable("DOTNET_ENVIRONMENT");

            return string.Equals(environmentName, "Development", StringComparison.OrdinalIgnoreCase);
        }

        private static RegistrarRadicacionEntranteRequestDto CanonicalizarRequest(RegistrarRadicacionEntranteRequestDto request)
        {
            var campos = request.Campos
                .Where(c => c != null && !string.IsNullOrWhiteSpace(c.NombreCampo))
                .Select(c => new CampoRadicacionDto
                {
                    IdDetallePlantillaRadicado = c.IdDetallePlantillaRadicado,
                    NombreCampo = c.NombreCampo.Trim(),
                    Valor = c.Valor?.Trim() ?? string.Empty
                })
                .ToList();

            var idTipoRadicado = request.TipoRadicado?.IdTipoRadicado ?? 0;
            if (idTipoRadicado <= 0)
            {
                var campoTipo = campos.FirstOrDefault(c => string.Equals(c.NombreCampo, "IdTipoRadicado", StringComparison.OrdinalIgnoreCase));

                if (campoTipo != null && int.TryParse(campoTipo.Valor, out var parsed) && parsed > 0)
                {
                    idTipoRadicado = parsed;
                }
            }

            var tipoRadicacion = request.TipoRadicado?.TipoRadicacion?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tipoRadicacion))
            {
                var campoTipoRad = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "TipoRadicado", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.NombreCampo, "TipoRadicacion", StringComparison.OrdinalIgnoreCase));
                tipoRadicacion = campoTipoRad?.Valor?.Trim() ?? string.Empty;
            }

            var idTipoPlantillaRdicado = request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado ?? 0;
            if (idTipoPlantillaRdicado <= 0)
            {
                var campoTipoPlantilla = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "Tipo_Radicado_plantilla", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(c.NombreCampo, "IdTipoPlantillaRdicado", StringComparison.OrdinalIgnoreCase));
                if (campoTipoPlantilla != null && int.TryParse(campoTipoPlantilla.Valor, out var parsedTipoPlantilla) && parsedTipoPlantilla > 0)
                {
                    idTipoPlantillaRdicado = parsedTipoPlantilla;
                }
            }

            var tipoPlantillaRadicado = request.TipoPlantillaRadicado?.TipoPlantillaRadicado?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(tipoPlantillaRadicado))
            {
                var campoTipoPlantillaTexto = campos.FirstOrDefault(c =>
                    string.Equals(c.NombreCampo, "TipoPlantillaRadicado", StringComparison.OrdinalIgnoreCase));
                tipoPlantillaRadicado = campoTipoPlantillaTexto?.Valor?.Trim() ?? string.Empty;
            }

            var radicadoRelacionados = request.radicadoRelacionados
                .Where(r => r != null
                    && (!string.IsNullOrWhiteSpace(r.consecutivoRelacionadohijo)
                        || r.idregistroradicadohijo > 0
                        || r.idplantillahijo > 0))
                .Select(r => new RadicadoRelacionadoDto
                {
                    consecutivoRelacionadohijo = r.consecutivoRelacionadohijo?.Trim() ?? string.Empty,
                    idregistroradicadohijo = r.idregistroradicadohijo,
                    idplantillahijo = r.idplantillahijo
                })
                .ToList();

            return new RegistrarRadicacionEntranteRequestDto
            {
                IdPlantilla = request.IdPlantilla,
                tipoModuloRadicacion = request.tipoModuloRadicacion > 0 ? request.tipoModuloRadicacion : 1,
                ASUNTO = request.ASUNTO?.Trim() ?? string.Empty,
                Remitente = new RemitenteRadicacionDto
                {
                    Nombre = request.Remitente?.Nombre?.Trim() ?? string.Empty,
                    id_Dest_Ext = request.Remitente?.id_Dest_Ext ?? 0
                },
                Destinatario = new DestinatarioRadicacionDto
                {
                    Destinatario = request.Destinatario?.Destinatario?.Trim() ?? string.Empty,
                    id_Remit_Dest_Int = request.Destinatario?.id_Remit_Dest_Int ?? 0
                },
                Tipo_tramite = new TipoTramiteRadicacionDto
                {
                    Descripcion = request.Tipo_tramite?.Descripcion?.Trim() ?? string.Empty,
                    tipo_doc_entrante = request.Tipo_tramite?.tipo_doc_entrante ?? 0
                },
                RE_flujo_trabajo = new FlujoTrabajoRadicacionDto
                {
                    NombreFlujo = request.RE_flujo_trabajo?.NombreFlujo?.Trim() ?? string.Empty,
                    id_tipo_flujo_workflow = request.RE_flujo_trabajo?.id_tipo_flujo_workflow ?? 0
                },
                TipoRadicado = new TipoRadicadoEntradaDto
                {
                    TipoRadicacion = tipoRadicacion,
                    IdTipoRadicado = idTipoRadicado
                },
                TipoPlantillaRadicado = new TipoPlantillaRadicadoDto
                {
                    TipoPlantillaRadicado = tipoPlantillaRadicado,
                    IdTipoPlantillaRdicado = idTipoPlantillaRdicado
                },
                expedienteRelacionado = new ExpedienteRelacionadoDto
                {
                    Expediente = request.expedienteRelacionado?.Expediente?.Trim() ?? string.Empty,
                    idExpediente = request.expedienteRelacionado?.idExpediente ?? 0
                },
                radicadoRelacionados = radicadoRelacionados,
                ANEXOS_COR = request.ANEXOS_COR?.Trim() ?? string.Empty,
                FECHALIMITERESPUESTA = request.FECHALIMITERESPUESTA?.Trim() ?? string.Empty,
                numeroFolios = request.numeroFolios,
                Campos = campos
            };
        }

    }
}
