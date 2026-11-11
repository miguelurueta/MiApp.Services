using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using Microsoft.AspNetCore.Http;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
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

    public sealed partial class RegistrarRadicacionEntranteService : IRegistrarRadicacionEntranteService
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
        private readonly MiApp.Services.Service.DateHelper.IDateHelper _dateHelper;
        private readonly IExpedienteRepository? _expedienteRepository;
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
        /// <param name="expedienteRepository">Lector existente de Expedientes; requerido si se informa una selección, con capacidad mínima diagnóstica cuando está disponible.</param>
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
            IHttpContextAccessor? httpContextAccessor = null,
            IExpedienteRepository? expedienteRepository = null)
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
            _expedienteRepository = expedienteRepository;
            _dateHelper = new MiApp.Services.Service.DateHelper.DateHelper();
        }

        /// <summary>Compone el alta con el proveedor de fecha registrado conservando el constructor historico.</summary>
        /// <param name="dateHelper">Proveedor existente del instante operativo local tipado.</param>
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
        /// <param name="expedienteRepository">Lector existente de Expedientes; requerido si se informa una selección, con capacidad mínima diagnóstica cuando está disponible.</param>
        public RegistrarRadicacionEntranteService(MiApp.Services.Service.DateHelper.IDateHelper dateHelper,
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
            IHttpContextAccessor? httpContextAccessor = null,
            IExpedienteRepository? expedienteRepository = null)
            : this(detallePlantillaRadicadoRepository, remitDestInternoRepository, systemPlantillaRadicadoRepository, registrarRepository, configuracionPlantillaService, solicitaParametrosRadicadosService, tipoDocEntranteRepository, validaCamposRadicacionService, validaPreRegistroWorkflowService, solicitaDatosActividadInicioFlujoRepository, raRadEstadosModuloRadicacionRepository, currentUserService, solicitaEstructuraRutaWorkflowService, solicitaExistenciaRadicadoRutaWorkflowService, registroRadicadoTareaWorkflowRepository, usuarioWorkflowRepository, gruposWorkflowRepository, logger, configuration, identidadWorkflowRepository, httpContextAccessor, expedienteRepository)
        {
            _dateHelper = dateHelper ?? throw new ArgumentNullException(nameof(dateHelper));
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

                var requestCanonico = CanonicalizarSolicitudRadicacion(request);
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

                var validacionExpediente = await ValidarExpedienteRelacionadoAntesDelAltaAsync(
                    requestCanonico, citaEstructuraTipoDoEntrante.data, defaultDbAlias, idUsuarioGestion);
                if (validacionExpediente != null) return validacionExpediente;

                var validacionRelacionados = await ValidarRadicadosRelacionadosAntesDelAltaAsync(requestCanonico, defaultDbAlias, idUsuarioGestion);
                if (validacionRelacionados != null) return validacionRelacionados;

                requestCanonico.TipoPlantillaRadicado = ResolverModalidadDocumentalDesdeRelacionesValidadas(
                    requestCanonico.expedienteRelacionado.idExpediente, requestCanonico.radicadoRelacionados.Count > 0);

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
                MiApp.Services.Service.DateHelper.FechaResultado? fechaOperacion;
                try { fechaOperacion = await _dateHelper.FormateaFechaAsync(); }
                catch (Exception causaFecha)
                {
                    var falloFecha = ErroresAltaRadicacion.CrearFalloFechaOperativa<RegistrarRadicacionEntranteResponseDto>(
                        _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"), causaFecha);
                    RegistrarEventoFalloAlta(falloFecha, idUsuarioGestion);
                    return falloFecha;
                }
                if (fechaOperacion == null || fechaOperacion.Estado != "YES" || fechaOperacion.FechaDateTIME == default)
                {
                    var falloFecha = ErroresAltaRadicacion.CrearFalloFechaOperativa<RegistrarRadicacionEntranteResponseDto>(
                        _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"));
                    RegistrarEventoFalloAlta(falloFecha, idUsuarioGestion);
                    return falloFecha;
                }
                var fechaOperativa = fechaOperacion.FechaDateTIME;
                parametrosBackendResult.data.TipoDocEntrante.ExtraParametros["FechaOperativaRadicacion"] = fechaOperativa;
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var estructuraPlantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _systemPlantillaRadicadoRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);

                if (!estructuraPlantilla.success || estructuraPlantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<RegistrarRadicacionEntranteResponseDto>(
                        estructuraPlantilla, _httpContextAccessor?.HttpContext?.TraceIdentifier, "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
                        "No se pudo encontrar la plantilla de radicación por defecto. Por favor, contacte a su administrador.");
                }

                requestCanonico.IdPlantilla = estructuraPlantilla.data.id_Plantilla;
                if (citaEstructuraTipoDoEntrante.data.system_plantilla_radicado_id_plantilla != requestCanonico.IdPlantilla)
                    return ErroresSeleccionPlantilla.RechazarTramiteDeOtraPlantilla<RegistrarRadicacionEntranteResponseDto>(
                        _httpContextAccessor?.HttpContext?.TraceIdentifier, "tipo_doc_entrante");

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

                // La configuración distingue módulos funcionales; Nuevo/Anexo/Relacionado describe vínculos documentales.
                var tipoRadicacionPlantilla = requestCanonico.tipoModuloRadicacion;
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

                var requiereWorkflowPorTipoEnvio = RequierePreparacionWorkflow(citaEstructuraTipoDoEntrante.data);
                if (citaEstructuraTipoDoEntrante.data.util_tipo_modulo_envio == 1
                    && (_raRadEstadosModuloRadicacionRepository is not ITraspasoAutomaticoWorkflowRadicacion
                        || _registroRadicadoTareaWorkflowRepository is not IRegistroWorkflowSinSeleccion))
                    return CrearFalloPropietarioInicial("DEPENDENCIA_NO_CONFIGURADA", "preparar-traspaso-modalidad-workflow");

                if (requiereWorkflowPorTipoEnvio
                    && requestCanonico.RE_flujo_trabajo?.id_tipo_flujo_workflow > 0
                    && actividadInicioFlujo.data == null)
                {
                    return CrearValidacionActividadInicialWorkflow(
                        requestCanonico.RE_flujo_trabajo.id_tipo_flujo_workflow, idUsuarioGestion);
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

                RegistrarAdvertenciaRespuestaOmitidaEnSoporte(citaEstructuraTipoDoEntrante.data, requestCanonico.IdPlantilla, idUsuarioGestion);

                AppResponses<RegistrarRadicacionEntranteResponseDto> registroResult;
                if (_registrarRepository is IRegistrarRadicacionEntranteConDiagnostico repositorioConDiagnostico)
                {
                    var diagnosticoRegistro = new DatabaseOperationDiagnostics();
                    registroResult = await repositorioConDiagnostico.RegistrarRadicacionEntranteConDiagnosticoAsync(
                        requestCanonico, idUsuarioRadicacion, idUsuarioGestion, defaultDbAlias, ipUsuario,
                        requestCanonico.tipoModuloRadicacion, moduloRegistro, estructuraPlantilla.data,
                        camposDinamicos.Data, parametrosBackendResult.data, citaEstructuraTipoDoEntrante.data, diagnosticoRegistro);
                    if (!registroResult.success
                        && registroResult.meta?.Metadata?.GetValueOrDefault("Operation") as string == "revalidate-da-template")
                    {
                        var origenSeleccion = new AppResponses<SystemPlantillaRadicado> { success = false, meta = registroResult.meta };
                        var rechazo = ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<RegistrarRadicacionEntranteResponseDto>(
                            origenSeleccion, _httpContextAccessor?.HttpContext?.TraceIdentifier);
                        return ErroresSeleccionPlantilla.ConservarFallosSecundariosSeleccion(rechazo, diagnosticoRegistro);
                    }
                    diagnosticoRegistro.ThrowIfFailed();
                }
                else registroResult = await _registrarRepository.RegistrarRadicacionEntranteAsync(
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
                        localGruposWorkflow,
                        registroResult.data.ConsecutivoRadicado,
                        fechaOperativa);

                    if (!registroTareaWorkflowResult.success)
                    {
                        var falloWorkflow = new AppResponses<RegistrarRadicacionEntranteResponseDto>
                        {
                            success = false,
                            message = registroTareaWorkflowResult.message,
                            errors = registroTareaWorkflowResult.errors,
                            meta = registroTareaWorkflowResult.meta,
                            data = null!
                        };
                        RegistrarEventoFalloAlta(falloWorkflow,idUsuarioGestion);
                        return falloWorkflow;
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
                    var actualizacionEstadoModulo = await ConfirmarVinculoInicialRadicacionWorkflowAsync(
                        registroResult.data,
                        localRegistroTareaWorkflowResultDto,
                        workflowValidation.data!);
                    if (!actualizacionEstadoModulo.success)
                    {
                        var falloVinculo = new AppResponses<RegistrarRadicacionEntranteResponseDto>
                        {
                            success = false,
                            message = actualizacionEstadoModulo.message,
                            errors = actualizacionEstadoModulo.errors,
                            meta = actualizacionEstadoModulo.meta,
                            data = null!
                        };
                        RegistrarEventoFalloAlta(falloVinculo,idUsuarioGestion);
                        return falloVinculo;
                    }

                    if (!actualizacionEstadoModulo.data)
                    {
                        return Validation(
                            "IdEstadoRadicado",
                            "No se pudo actualizar el estado del modulo de radicacion despues de registrar la tarea workflow");
                    }
                }

                if (registroResult.success && registroResult.data != null && citaEstructuraTipoDoEntrante.data.util_tipo_modulo_envio == 1)
                    return await ConfirmarContinuidadModalidadWorkflowAsync(registroResult, requestCanonico, citaEstructuraTipoDoEntrante.data,
                        estructuraPlantilla.data, workflowValidation.data!, actividadInicioFlujo.data, usuarioWorkflowInterno!, localGruposWorkflow!,
                        idUsuarioRadicacion, defaultDbAlias, fechaOperativa);

                if (registroResult.success && registroResult.data != null)
                    CompletarContextoDocumentalAltaConfirmada(registroResult.data, citaEstructuraTipoDoEntrante.data.util_tipo_modulo_envio,
                        localRegistroTareaWorkflowResultDto.idTareaWorkflow > 0
                            ? localRegistroTareaWorkflowResultDto.idTareaWorkflow : existenciaWorkflowResult.data?.IdTareaWorkflow,
                        localRegistroTareaWorkflowResultDto.idTareaWorkflow > 0 ? workflowValidation.data?.RutaWorkflow?.id_Ruta : null);

                if (!registroResult.success && registroResult.meta != null)
                {
                    registroResult.meta.RequestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
                    _logger?.LogWarning("Radicacion RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId}",
                        registroResult.meta.RequestId, registroResult.meta.Metadata?.GetValueOrDefault("Stage"),
                        registroResult.meta.Metadata?.GetValueOrDefault("Operation"), registroResult.errors?.OfType<AppError>().FirstOrDefault()?.Code,
                        registroResult.meta.Status, _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion);
                }
                return registroResult;
            }
            catch (DatabaseOperationDiagnosticException fallo)
            {
                var respuesta = ErroresAltaRadicacion.CrearFalloTransaccionRadicacion<RegistrarRadicacionEntranteResponseDto>(
                    fallo.Diagnostic, _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"));
                _logger?.LogWarning("Radicacion RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId}",
                    respuesta.meta!.RequestId, respuesta.meta.Metadata!["Stage"], respuesta.meta.Metadata["Operation"],
                    respuesta.errors.OfType<AppError>().First().Code, respuesta.meta.Status, _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion);
                return respuesta;
            }
            catch (Exception ex)
            {
                var respuesta = ErroresAltaRadicacion.CrearFalloInesperadoRegistro<RegistrarRadicacionEntranteResponseDto>(
                    "Error al registrar radicacion entrante", _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"), ex);
                RegistrarEventoFalloAlta(respuesta, idUsuarioGestion);
                return respuesta;
            }
        }

        /// <summary>Rechaza un flujo sin actividad inicial antes del alta, conservando el mensaje compatible y publicando diagnóstico seguro correlacionado.</summary>
        /// <param name="idFlujoTrabajo">Identidad positiva del flujo solicitado cuya actividad inicial no se pudo resolver.</param>
        /// <param name="idUsuarioGestion">Actor autenticado ya resuelto, utilizado para correlacionar el rechazo sin registrar datos documentales.</param>
        /// <returns>Validación con código estable, mensaje funcional y metadata segura; no registra el radicado ni crea tareas.</returns>
        private AppResponses<RegistrarRadicacionEntranteResponseDto> CrearValidacionActividadInicialWorkflow(
            int idFlujoTrabajo, int idUsuarioGestion)
        {
            const string codigo = "RADICACION_REGISTRO_FLUJO_SIN_INICIO";
            var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var mensaje = $"No existe actividad inicial configurada para el flujo workflow {idFlujoTrabajo}";
            var respuesta = new AppResponses<RegistrarRadicacionEntranteResponseDto>
            {
                success = false, message = mensaje, data = null!,
                errors = [new AppError { Type = "Validation", Code = codigo, Message = mensaje,
                    UserMessage = mensaje, Field = "RE_flujo_trabajo.id_tipo_flujo_workflow" }],
                meta = new AppMeta { Status = "error", RequestId = requestId, Metadata = new Dictionary<string, object?>
                {
                    ["Stage"] = "validation", ["Operation"] = "validar-actividad-inicial-workflow",
                    ["TechnicalCode"] = "WORKFLOW_INITIAL_ACTIVITY_NOT_CONFIGURED",
                    ["TechnicalDetail"] = "El flujo solicitado no dispone de una actividad inicial utilizable."
                }}
            };
            _logger?.LogWarning("Radicacion RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId}",
                requestId, "validation", "validar-actividad-inicial-workflow", codigo, respuesta.meta.Status,
                _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion);
            return respuesta;
        }

        /// <summary>Proyecta el contexto de un alta documental confirmada usando sus hechos persistidos; Workflow directo conserva su recorrido previo.</summary>
        /// <param name="alta">Resultado confirmado del repositorio con estado, dirección y contexto capturados dentro de la transacción.</param>
        /// <param name="modalidadBackend">Modalidad verificada del trámite; únicamente 2 y 3 habilitan gestión documental de Radicación.</param>
        /// <param name="idTareaConfirmada">Tarea existente o creada y vinculada con éxito; nula cuando no existe Workflow.</param>
        /// <param name="rutaEfectivaConfirmada">Ruta utilizada para crear y vincular la tarea nueva; no se suplanta con la ruta configurada.</param>
        private static void CompletarContextoDocumentalAltaConfirmada(RegistrarRadicacionEntranteResponseDto alta,
            int modalidadBackend, long? idTareaConfirmada, int? rutaEfectivaConfirmada)
        {
            if (modalidadBackend is not (2 or 3) || alta.EstadoActual != 0
                || alta.ReturnRegistraRadicacion.IdEstadoRadicado <= 0 || alta.ContextoDocumental == null) return;
            var contexto = alta.ContextoDocumental;
            alta.IdTareaWorkflow = modalidadBackend == 2 && idTareaConfirmada > 0 ? idTareaConfirmada : null;
            alta.IdRutaWorkflow = alta.IdTareaWorkflow > 0 && rutaEfectivaConfirmada > 0 ? rutaEfectivaConfirmada : null;
            alta.ContextoDocumental = ContextoDocumentalRadicacionMapper.CrearContextoDocumental(
                contexto.IdTipoTramite, alta.TipoPlantillaId, contexto.IdGabinete, contexto.NombreGabinete,
                contexto.NombreTramite, contexto.UtilEstadoPendienteRad, alta.IdRutaWorkflow, contexto.IdRutaWorkflowConfigurada);
            alta.RequiereGestionDocumental = true;
            alta.TieneTramiteDocumentalActivoEstado0 = true;
            alta.DestinoPostRegistro = "documentos";
        }

        /// <summary>Exige expediente según el trámite backend y confirma cualquier identidad informada antes de preparar escrituras; resuelve el código canónico sin modificar la entrada original.</summary>
        /// <param name="requestCanonico">Copia normalizada de la solicitud; recibe identidad y código confirmados por backend.</param>
        /// <param name="tipoDocumento">Configuración backend cuya bandera igual a uno exige una selección.</param>
        /// <param name="defaultDbAlias">Alias DA autenticado donde debe existir el expediente.</param>
        /// <param name="idUsuarioGestion">Actor resuelto para correlacionar el rechazo sin publicar datos documentales.</param>
        /// <returns>Nulo si la ausencia es opcional o la identidad está validada; rechazo compatible si falta, no está activa o falla la consulta.</returns>
        private async Task<AppResponses<RegistrarRadicacionEntranteResponseDto>?> ValidarExpedienteRelacionadoAntesDelAltaAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico, TipoDocEntrante tipoDocumento, string defaultDbAlias, int idUsuarioGestion)
        {
            var seleccion = requestCanonico.expedienteRelacionado;
            var id = seleccion?.idExpediente ?? 0;
            var tieneTexto = !string.IsNullOrWhiteSpace(seleccion?.Expediente)
                || (requestCanonico.Campos ?? []).Any(c => c != null
                    && !string.IsNullOrWhiteSpace(c.Valor)
                    && (string.Equals(c.NombreCampo, "Expediente", StringComparison.OrdinalIgnoreCase)
                        || (string.Equals(c.NombreCampo, "id_Expediente", StringComparison.OrdinalIgnoreCase)
                            && c.Valor.Trim() != "0")));
            if (id < 0 || (id == 0 && tieneTexto))
                return CrearFalloExpedienteRelacionado("INVALID", idUsuarioGestion);
            if (id == 0)
                return tipoDocumento.obliga_exp_radicado == 1 ? CrearFalloExpedienteRelacionado("REQUIRED", idUsuarioGestion) : null;
            if (_expedienteRepository == null)
                return CrearFalloExpedienteRelacionado("DEPENDENCY_UNAVAILABLE", idUsuarioGestion);
            var diagnostico = new DatabaseOperationDiagnostics();
            if (_httpContextAccessor?.HttpContext is { } contexto)
                contexto.Items["RadicacionExpedienteDiagnostico"] = diagnostico;
            try
            {
                MiApp.DTOs.DTOs.GestorDocumental.Expedientes.ExpedienteDetalleDto? expediente;
                if (_expedienteRepository is IConsultaExpedienteRadicacionConDiagnostico lector)
                {
                    var lectura = await lector.ConsultarExpedienteParaRadicacionAsync(id, defaultDbAlias, diagnostico);
                    if (diagnostico.Failed || !lectura.success)
                        return CrearFalloExpedienteRelacionado("QUERY_FAILED", idUsuarioGestion,
                            diagnostico.Cause != null ? new DatabaseOperationDiagnosticException(diagnostico) : null);
                    expediente = lectura.data;
                }
                else expediente = await _expedienteRepository.GetByIdAsync(id, defaultDbAlias);
                if (expediente == null) return CrearFalloExpedienteRelacionado("NOT_FOUND", idUsuarioGestion);
                if (expediente.IdExpediente != id || string.IsNullOrWhiteSpace(expediente.CodigoUnico))
                    return CrearFalloExpedienteRelacionado("INCONSISTENT", idUsuarioGestion);
                if (expediente.EstadoExpediente != 1) return CrearFalloExpedienteRelacionado("NOT_AVAILABLE", idUsuarioGestion);
                requestCanonico.expedienteRelacionado = new ExpedienteRelacionadoDto
                { idExpediente = expediente.IdExpediente, Expediente = expediente.CodigoUnico.Trim() };
                return null;
            }
            catch (Exception causa)
            {
                diagnostico.Capture("read-expediente-radicacion", causa);
                return CrearFalloExpedienteRelacionado("QUERY_FAILED", idUsuarioGestion, new DatabaseOperationDiagnosticException(diagnostico));
            }
        }

        /// <summary>Publica el rechazo seguro de expediente y registra su mismo RequestId; un fallo auxiliar del logger no cambia el rechazo ni expone excepciones.</summary>
        /// <param name="motivo">Clave del catálogo de expediente relacionado.</param>
        /// <param name="idUsuarioGestion">Actor autenticado, usado solo como identificador técnico.</param>
        /// <param name="causa">Causa interna opcional preservada y proyectada mediante una lista permitida.</param>
        /// <returns>Respuesta fallida compatible que mantiene el diagnóstico seguro en Production.</returns>
        private AppResponses<RegistrarRadicacionEntranteResponseDto> CrearFalloExpedienteRelacionado(
            string motivo, int idUsuarioGestion, Exception? causa = null)
        {
            var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
            var respuesta = ExpedienteRelacionadoRadicacionErrors.CrearRespuestaFalloExpedienteRelacionado(motivo, requestId, causa);
            try
            {
                _logger?.LogWarning("Radicacion expediente RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId}",
                    requestId, respuesta.meta!.Metadata!["Stage"], respuesta.meta.Metadata["Operation"],
                    ((AppError)respuesta.errors![0]).Code, respuesta.meta.Status, _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion);
            }
            catch (Exception falloLog)
            {
                if (_httpContextAccessor?.HttpContext is { } contexto)
                    contexto.Items["RadicacionExpedienteLoggingFailure"] = falloLog;
            }
            return respuesta;
        }

        /// <summary>Advierte la prioridad de soporte documental sobre requiere_respuesta sin impedir el alta por un fallo auxiliar del logger.</summary>
        /// <param name="tipoDocumento">Configuración backend; solo modalidad 3 con respuesta activada requiere este aviso.</param>
        /// <param name="idPlantilla">Plantilla validada del documento, incluida como identificador técnico sin contenido documental.</param>
        /// <param name="idUsuarioGestion">Actor autenticado usado para correlacionar el evento técnico.</param>
        /// <remarks>Conserva una excepción exclusiva de logging en HttpContext.Items cuando hay petición; no se serializa ni se registra cruda. Los errores de persistencia quedan fuera de este helper.</remarks>
        private void RegistrarAdvertenciaRespuestaOmitidaEnSoporte(TipoDocEntrante tipoDocumento, int idPlantilla, int idUsuarioGestion)
        {
            if (tipoDocumento.util_tipo_modulo_envio != 3 || tipoDocumento.requiere_respuesta != 1 || _logger == null)
                return;
            try
            {
                var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N");
                _logger.LogWarning("Radicacion RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId} IdPlantilla {IdPlantilla} IdTipoTramite {IdTipoTramite} ConfiguredRequiresResponse {ConfiguredRequiresResponse} EffectiveRequiresResponse {EffectiveRequiresResponse}",
                    requestId, "policy", "resolver-respuesta-soporte", "RADICACION_SOPORTE_RESPUESTA_OMITIDA", "WARNING",
                    _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion, idPlantilla, tipoDocumento.id_Tipo_Doc_Entrante, true, false);
            }
            catch (Exception falloRegistro)
            {
                if (_httpContextAccessor?.HttpContext is { } contexto)
                    contexto.Items["RadicacionSoporteAdvertenciaLoggingFailure"] = falloRegistro;
            }
        }

        /// <summary>Registra la proyección controlada de un fallo del alta con la misma correlación de la respuesta.</summary>
        /// <param name="respuesta">Respuesta fallida con metadata técnica ya sanitizada por la factoría del módulo.</param>
        /// <param name="idUsuarioGestion">Actor autenticado disponible para correlacionar la operación.</param>
        private void RegistrarEventoFalloAlta(AppResponses<RegistrarRadicacionEntranteResponseDto> respuesta, int idUsuarioGestion)
        {
            _logger?.LogWarning("Radicacion RequestId {RequestId} Stage {Stage} Operation {Operation} ErrorCode {ErrorCode} MetaStatus {MetaStatus} DurationMs {DurationMs} UsuarioId {UsuarioId}",
                respuesta.meta?.RequestId, respuesta.meta?.Metadata?.GetValueOrDefault("Stage"),
                respuesta.meta?.Metadata?.GetValueOrDefault("Operation"), respuesta.errors?.OfType<AppError>().FirstOrDefault()?.Code,
                respuesta.meta?.Status, _relojPreparacion.ElapsedMilliseconds, idUsuarioGestion);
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

        /// <summary>Valida la preparación Workflow de modalidades uno y dos antes del alta; las demás conservan su recorrido.</summary>
        /// <param name="requestCanonico">Solicitud normalizada con datos de configuración backend.</param>
        /// <param name="defaultDbAlias">Alias DA autenticado para consultar las relaciones del trámite.</param>
        /// <param name="tipoDocEntrante">Trámite backend que determina si requiere preparación Workflow.</param>
        /// <returns>Preparación de ruta y relaciones, rechazo existente o ausencia explícita cuando no aplica.</returns>
        private async Task<AppResponses<ValidaPreRegistroWorkflowResultDto?>> ValidarPreRegistroWorkflowAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            string defaultDbAlias,
            TipoDocEntrante tipoDocEntrante)
        {
            if (!RequierePreparacionWorkflow(tipoDocEntrante))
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

        /// <summary>Conserva la consulta de ruta de los consumidores sin preparación Workflow; uno y dos usan su validación previa.</summary>
        /// <param name="requestCanonico">Solicitud normalizada con la identidad de destino utilizada por el recorrido existente.</param>
        /// <param name="tipoDocEntrante">Configuración backend que distingue la preparación Workflow de la consulta interna anterior.</param>
        /// <returns>Ruta interna cuando corresponde, ausencia cuando ya fue preparada o rechazo controlado existente.</returns>
        private async Task<AppResponses<SolicitaEstructuraRutaWorkflowDto?>> ValidarRutaWorkflowInternaAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante tipoDocEntrante)
        {
            try
            {
                if (RequierePreparacionWorkflow(tipoDocEntrante))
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
            if (!RequierePreparacionWorkflow(tipoDocumento)) return GruposWorkflowValidationResult.Success(null);
            try
            {
                if (actorWorkflow == null || actorWorkflow.Grupos_Workflow_Id_Grupo <= 0)
                    return GruposWorkflowValidationResult.Failure(CrearFalloPropietarioInicial("GRUPO_ACTIVIDAD_INVALIDOS", "validar-grupo-actividad-ruta"));
                if (idRutaBackend <= 0 || actorWorkflow.Grupos_Workflow_Rutas_Workflow_id_Ruta != idRutaBackend
                    || tipoDocumento.util_tipo_modulo_envio == 1 && tipoDocumento.id_ruta != idRutaBackend)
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

        /// <summary>Separa la preparación compartida de1/2 de la creación y confirmación de gestión exclusivas de2.</summary>
        /// <param name="tipoDocumento">Modalidad canónica leída por backend.</param>
        /// <returns>Verdadero para preparar la continuidad Workflow de1 o la gestión Radicación de2.</returns>
        private static bool RequierePreparacionWorkflow(TipoDocEntrante tipoDocumento)
            => tipoDocumento.util_tipo_modulo_envio is 1 or 2;

        private static bool RequiereWorkflowPorTipoEnvio(TipoDocEntrante citaEstructuraTipoDoEntrante)
        {
            return citaEstructuraTipoDoEntrante.util_tipo_modulo_envio == 2;
        }

        /// <summary>Completa el flujo configurado por backend en modalidades uno y dos cuando la solicitud no trae uno positivo.</summary>
        /// <param name="requestCanonico">Copia canónica que recibe la identidad del flujo configurado.</param>
        /// <param name="citaEstructuraTipoDoEntrante">Trámite backend con modalidad y flujo predeterminado.</param>
        private static void NormalizarFlujoWorkflowDesdeBackend(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante citaEstructuraTipoDoEntrante)
        {
            if (!RequierePreparacionWorkflow(citaEstructuraTipoDoEntrante))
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

        /// <summary>Crea la tarea inicial del actor con el consecutivo definitivo y el instante operativo del alta, conservando diagnóstico de persistencia.</summary>
        /// <param name="requestCanonico">Solicitud documental validada que conserva destinatario y configuración de flujo.</param>
        /// <param name="tipoDocEntrante">Configuración backend de gabinete y modalidad del trámite.</param>
        /// <param name="workflowValidation">Ruta y relaciones de campos previamente validadas por el servidor.</param>
        /// <param name="actividadInicioFlujo">Actividad inicial canónica cuando el trámite pertenece a un flujo.</param>
        /// <param name="usuarioWorkflowInterno">Identidad Workflow única del actor autenticado.</param>
        /// <param name="gruposWorkflow">Grupo validado que aporta la actividad inicial del actor.</param>
        /// <param name="consecutivoGenerado">Consecutivo definitivo del documento, independiente de hints del cliente.</param>
        /// <param name="fechaOperativa">Instante local capturado una sola vez para las escrituras de la operación.</param>
        /// <param name="tareaEsperada">Tarea previamente vinculada para recuperar el traspaso1, o cero para una creación nueva.</param>
        /// <param name="diagnosticoCompartido">Canal interno opcional para preservar la causa Workflow durante la confirmación DA de1.</param>
        /// <returns>Tarea creada o fallo controlado con causa técnica disponible y sanitizada.</returns>
        private async Task<AppResponses<RegistroTareaWorkflowResultDto>> RegistrarTareaWorkflowInternaAsync(
            RegistrarRadicacionEntranteRequestDto requestCanonico,
            TipoDocEntrante tipoDocEntrante,
            ValidaPreRegistroWorkflowResultDto workflowValidation,
            SolicitaDatosActividadInicioFlujo? actividadInicioFlujo,
            UsuarioWorkflow usuarioWorkflowInterno,
            GruposWorkflow gruposWorkflow,
            string consecutivoGenerado,
            DateTime fechaOperativa, long tareaEsperada = 0, DatabaseOperationDiagnostics? diagnosticoCompartido = null)
        {
            var diagnostico = diagnosticoCompartido ?? new DatabaseOperationDiagnostics();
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

                var idRegistroActividadInicialDelFlujo = idFlujoTrabajo > 0 ? actividadInicioFlujo!.IdRegistroActividadFlujoTrabajo : 0;
                var idUsuarioWorkflowFlujoTrabajo = idFlujoTrabajo > 0 ? actividadInicioFlujo!.IdUsuarioWorkflowFlujoTrabajo : 0;

                foreach (var relacion in workflowValidation.Relaciones)
                {
                    if (string.Equals(relacion.NombreCampoPlantilla?.Trim(), "Consecutivo_Rad", StringComparison.OrdinalIgnoreCase))
                        relacion.DatoCampoPlantilla = consecutivoGenerado;
                    else if (string.Equals(relacion.NombreCampoPlantilla?.Trim(), "Fecha_Radicado", StringComparison.OrdinalIgnoreCase))
                        relacion.DatoCampoPlantilla = fechaOperativa.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
                }

                var resultado = tipoDocEntrante.util_tipo_modulo_envio == 1
                    ? await ((IRegistroWorkflowSinSeleccion)_registroRadicadoTareaWorkflowRepository).RegistrarTareaWorkflowSinSeleccionAsync(
                    rutaWorkflow.id_Ruta,
                    rutaWorkflow.Nombre_Ruta,
                    tipoDocEntrante.codigo_gabinete_workflow,
                    null,
                    gruposWorkflow.id_Actividad,
                    usuarioWorkflowInterno.idU_suario,
                    idFlujoTrabajo,
                    idRegistroActividadInicialDelFlujo,
                    idUsuarioWorkflowFlujoTrabajo,
                    estadoActividaModuloRad: 0,
                    estadoModuloRadicado: tipoDocEntrante.activo_modulo_respuesta,
                    estadoRecuperacionFlujoTrabajo: 0,
                    workflowValidation.Relaciones,
                    fechaOperativa,
                    defaultDbAliasWorkflow, diagnostico, tareaEsperada)
                    : await _registroRadicadoTareaWorkflowRepository.RegistrarTareaWorkflowAsync(
                    rutaWorkflow.id_Ruta,
                    rutaWorkflow.Nombre_Ruta,
                    tipoDocEntrante.codigo_gabinete_workflow,
                    null,
                    gruposWorkflow.id_Actividad,
                    usuarioWorkflowInterno.idU_suario,
                    idFlujoTrabajo,
                    idRegistroActividadInicialDelFlujo,
                    idUsuarioWorkflowFlujoTrabajo,
                    estadoActividaModuloRad: 1,
                    estadoModuloRadicado: tipoDocEntrante.activo_modulo_respuesta,
                    estadoRecuperacionFlujoTrabajo: 0,
                    workflowValidation.Relaciones,
                    fechaOperativa,
                    defaultDbAliasWorkflow, diagnostico);
                diagnostico.ThrowIfFailed();
                if (!resultado.success)
                {
                    diagnostico.Capture("register-wf-task",null);
                    return ErroresAltaRadicacion.CrearFalloWorkflowRadicacion<RegistroTareaWorkflowResultDto>(
                        "registrar-tarea-workflow",_httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"),diagnostico);
                }
                return resultado;
            }
            catch (Exception ex)
            {
                if (!diagnostico.Failed) diagnostico.Capture("register-wf-task",ex);
                return ErroresAltaRadicacion.CrearFalloWorkflowRadicacion<RegistroTareaWorkflowResultDto>(
                    "registrar-tarea-workflow",_httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"),diagnostico);
            }
        }

        /// <summary>Confirma en DA el vínculo del alta con la tarea nueva y su marcador, sin finalizar la etapa de Radicación.</summary>
        /// <param name="registroResult">Resultado confirmado del alta DA con consecutivo e identificador de estado.</param>
        /// <param name="registroTareaWorkflowResult">Tarea confirmada por la persistencia Workflow.</param>
        /// <param name="workflowValidation">Ruta backend cuya identidad debe conservar el vínculo.</param>
        /// <returns>Confirmación del vínculo o fallo funcional con diagnóstico seguro cuando está disponible.</returns>
        private async Task<AppResponses<bool>> ConfirmarVinculoInicialRadicacionWorkflowAsync(
            RegistrarRadicacionEntranteResponseDto registroResult,
            RegistroTareaWorkflowResultDto registroTareaWorkflowResult,
            ValidaPreRegistroWorkflowResultDto workflowValidation)
        {
            var diagnostico = new DatabaseOperationDiagnostics();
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

                if (_raRadEstadosModuloRadicacionRepository is IConfirmacionVinculoRadicacionConDiagnostico confirmacion)
                {
                    var resultado = await confirmacion.ConfirmarVinculoWorkflowRadicacionAsync(defaultDbAlias,idEstadoRadicado,
                        radicado,0,idRutaWorkflow,registroTareaWorkflowResult.idTareaWorkflow,diagnostico);
                    diagnostico.ThrowIfFailed();
                    if(!resultado.success)
                    {
                        diagnostico.Capture("bind-radicacion-workflow",null);
                        return ErroresAltaRadicacion.CrearFalloWorkflowRadicacion<bool>("confirmar-vinculo-radicacion",
                            _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"),diagnostico);
                    }
                    return resultado;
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
                if(!diagnostico.Failed)diagnostico.Capture("bind-radicacion-workflow",ex);
                return ErroresAltaRadicacion.CrearFalloWorkflowRadicacion<bool>("confirmar-vinculo-radicacion",
                    _httpContextAccessor?.HttpContext?.TraceIdentifier ?? Guid.NewGuid().ToString("N"),diagnostico);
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

        /// <summary>Copia y normaliza el formulario sin modificar el original; conserva referencias incompletas no vacías para validarlas antes del alta.</summary>
        /// <param name="request">Solicitud pública cuyos textos, campos y referencias se copian al contexto canónico.</param>
        /// <returns>Copia normalizada con listas no nulas y valores que posteriormente contrastan las validaciones backend.</returns>
        private static RegistrarRadicacionEntranteRequestDto CanonicalizarSolicitudRadicacion(RegistrarRadicacionEntranteRequestDto request)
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

            var radicadoRelacionados = (request.radicadoRelacionados ?? [])
                .Where(r => r != null
                    && (!string.IsNullOrWhiteSpace(r.consecutivoRelacionadohijo)
                        || r.idregistroradicadohijo != 0
                        || r.idplantillahijo != 0))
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
