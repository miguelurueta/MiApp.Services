using DocuArchiCore.Abstractions.Security;
using MiApp.DTOs.DTOs.Account;
using MiApp.Models.Models.Docuarchi.Usuario;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Repositorio.Account;
using MiApp.Repository.DataAccess;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Account;
using MiApp.Repository.Repositorio.Docuarchi.Usuario;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Docuarchi.Inicio;
using MiApp.Services.Service.Docuarchi.Usuario;
using MiApp.Services.Service.GestorDocumental.Inicio;
using MiApp.Services.Service.SessionHelper;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Workflow.Inicio;
using MiApp.Services.Service.Workflow.Usuario;
using Microsoft.AspNetCore.Http;


namespace MiApp.Services.Service.Account
{
    public interface IInicioSesionL
    {
        Task<AppResponse<ValidaUsuarioDTO>> ValidaUserAplicacion(int IdEmpresa, int IdModulo, string User, string Pasword);
        Task<AppResponse<object>> SolicitaCaraterizacionUsuarioLogueado(string nombreModulo);
    }
    public class InicioSesionL : IInicioSesionL
    {
        private readonly IRemitDestInternoL _RemitDestInternoL;
        private readonly IEmpresaGestionDocumentalR _EmpresaGestionDocumentalR;
        private readonly IInicioModuloGestorL inicioModuloGestorL;
        private readonly ISesionActual _sesion;
        private readonly ISesionGestionDocumental sesionGestionDocumental1;
        private readonly ISesionDocuArchi sesionDocuArchi;
        private readonly ISesionWorkflow sesionWorkflow;
        private readonly ISesionGeneral sesionGeneral;
        private readonly IUsuariosDAR _usuariosDAR;
        private readonly IUsuarioWorkflowR _usuarioWorkflowR;
        private readonly ISesionGestionDocumental sesionGestionDocumental;
        private readonly IGestorModuloR _GestorModuloR;
        private readonly IUsuarioWorkflowL _UsuarioWorkflowL;
        private readonly IIncioModuloWorkflowL _IncioModuloWorkflowL;
        private readonly IUsuariosDAL _UsuariosDAL;
        private readonly IInicioModuloDocuarchiL _IncioModuloDocuarchiL;
        private readonly IRemitDestInternoR _remitDestInternoR;
        private readonly IHttpContextAccessor _contextAccessor;
        private readonly SessionConfigDTO   _sessionConfig;
        private readonly IHttpContextAccessor _http;
        private readonly ISesionActualCleaner sesionActualCleaner;
        private readonly ISessionHelperService sessionHelper;
        private readonly IHttpContextAccessor _httpContext;
        public InicioSesionL(IRemitDestInternoL remitDestInternoL, IEmpresaGestionDocumentalR empresaGestionDocumentalR, ISesionActual sesion, ISesionGestionDocumental sesionGestionDocumental, IInicioModuloGestorL inicioModuloGestorL, IGestorModuloR gestorModuloR, IUsuarioWorkflowL usuarioWorkflowL, IIncioModuloWorkflowL incioModuloWorkflowL, IUsuariosDAL usuariosDAL, IInicioModuloDocuarchiL incioModuloDocuarchiL, IRemitDestInternoR remitDestInternoR, IUsuarioWorkflowR usuarioWorkflowR, IUsuariosDAR usuariosDAR, ISesionGestionDocumental sesionGestionDocumental1, ISesionDocuArchi sesionDocuArchi, ISesionWorkflow sesionWorkflow, ISesionGeneral sesionGeneral, IHttpContextAccessor contextAccessor, SessionConfigDTO sessionConfig, IHttpContextAccessor http, ISesionActualCleaner sesionActualCleaner, ISessionHelperService sessionHelper, IHttpContextAccessor httpContext)
        {
            _RemitDestInternoL = remitDestInternoL;
            _EmpresaGestionDocumentalR = empresaGestionDocumentalR;
            _sesion = sesion;
            this.sesionGestionDocumental = sesionGestionDocumental;
            this.inicioModuloGestorL = inicioModuloGestorL;
            _GestorModuloR = gestorModuloR;
            _UsuarioWorkflowL = usuarioWorkflowL;
            _IncioModuloWorkflowL = incioModuloWorkflowL;
            _UsuariosDAL = usuariosDAL;
            _IncioModuloDocuarchiL = incioModuloDocuarchiL;
            _remitDestInternoR = remitDestInternoR;
            _usuarioWorkflowR = usuarioWorkflowR;
            _usuariosDAR = usuariosDAR;
            this.sesionGestionDocumental1 = sesionGestionDocumental1;
            this.sesionDocuArchi = sesionDocuArchi;
            this.sesionWorkflow = sesionWorkflow;
            this.sesionGeneral = sesionGeneral;
            _contextAccessor = contextAccessor;
            _sessionConfig = sessionConfig;
            _http = http;
            this.sesionActualCleaner = sesionActualCleaner;
            this.sessionHelper = sessionHelper;
            _httpContext = httpContext;
        }

        public async Task<AppResponse<ValidaUsuarioDTO>> ValidaUserAplicacion(int IdEmpresa, int IdModulo, string User, string Pasword)
        {
            try
            {
                sesionActualCleaner.LimpiarSesionActual();
                // 🧭 1. Validar estructura del módulo
                var Result = await _GestorModuloR.SolicitaEstructuraModulo(IdModulo);

                // 1️⃣ Validar respuesta general
                if (Result == null || Result.Success != true)
                {
                    return new AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = Result?.Message ?? "Respuesta nula del servicio",
                        ErrorMessage = Result?.Message ?? "Respuesta nula del servicio",
                        Data = null
                    };
                }

                // 2️⃣ Validar que Data exista
                if (Result.Data == null)
                {
                    return new AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = "La estructura del módulo no contiene datos.",
                        ErrorMessage = "Result.Data es null.",
                        Data = null
                    };
                }

                // 3️⃣ Validar que el campo TIPO_MODULO exista y no sea vacío
                if (string.IsNullOrWhiteSpace(Result.Data.TIPO_MODULO))
                {
                    return new AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = "El módulo no contiene un TIPO_MODULO válido.",
                        ErrorMessage = "Result.Data.TIPO_MODULO es null o vacío.",
                        Data = null
                    };
                }

                string TipoModulo = Result.Data.TIPO_MODULO;
                string defaultDbAlias = Result.Data.defaultDbAlias;

                int IdUsuarioGestion = 0;
                int IdUsuarioWorkflow = 0;
                int IdUsuarioDocuarchi = 0;

                AppResponse<RemitDestInterno> RestUserGestion = null;
                AppResponse<UsuarioWorkflow> RestUserWorkflow = null;
                AppResponse<UsuariosDA> RestUserDocuarchi = null;

                // 🧭 2. Validar t0ipo de módulo
                switch (TipoModulo)
                {
                    case "GESTOR DOCUMENTAL":

                        RestUserGestion = await _RemitDestInternoL.ValidaUsuarioGestion(User, Pasword, defaultDbAlias);

                        if (RestUserGestion.Success != true)
                        {
                            return new AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestUserGestion.Message,
                                ErrorMessage = RestUserGestion.Message,
                                Data = null
                            };
                        }

                        // ✅ Validación totalmente segura
                        if (RestUserGestion.Data != null && RestUserGestion.Data.Id_Remit_Dest_Int > 0)
                        {
                            IdUsuarioGestion = RestUserGestion.Data.Id_Remit_Dest_Int;
                        }
                        else
                        {
                            // Opcional: manejar caso cuando Data viene null o Id = 0
                            IdUsuarioGestion = 0;
                        }
                        if (RestUserGestion.Data != null)
                        {
                            var RestUserGestio_ = await inicioModuloGestorL.IniciaModuloGestor(
                             RestUserGestion.Data,
                             defaultDbAlias,
                             IdModulo);
                            if (!RestUserGestio_.Success)
                            {
                                return new AppResponse<ValidaUsuarioDTO>
                                {
                                    Success = false,
                                    Message = RestUserGestio_.Message,
                                    ErrorMessage = RestUserGestio_.Message,
                                    Data = null
                                };
                            }
                        }

                        //sesionGestionDocumental.GA_LOGINUSUARIOGESTION = RestUserGestion.Data.Login_Usuario;
                        break;

                    case "WORKFLOW DOCUMENTAL":
                        RestUserWorkflow = await _UsuarioWorkflowL.ValidaUsuarioWorkflow(User, Pasword, defaultDbAlias);

                        // Validar respuesta general y que Data NO sea null
                        if (RestUserWorkflow == null ||
                            RestUserWorkflow.Message != "YES" ||
                            RestUserWorkflow.Data == null)
                        {
                            return new AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestUserWorkflow?.Message ?? "Error desconocido",
                                ErrorMessage = RestUserWorkflow?.ErrorMessage ?? RestUserWorkflow?.Message ?? "DATA_NULL",
                                Data = null
                            };
                        }

                        var RestInicioWorkflow = await _IncioModuloWorkflowL.IniciaModuloWorkflow(
                             RestUserWorkflow.Data.idU_suario,
                            defaultDbAlias,
                            true,
                            Result.Data,
                            true,
                            "");
                        if (!RestInicioWorkflow.Success)
                        {
                            return new AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestInicioWorkflow.Message,
                                ErrorMessage = RestInicioWorkflow.Message,
                                Data = null
                            };
                        }
                        //IdUsuarioWorkflow = RestUserWorkflow.Data.idU_suario;
                        break;

                    case "DOCUARCHI CONTENEDOR":
                        RestUserDocuarchi = await _UsuariosDAL.ValidaUsuarioDocuarchi(User, Pasword, defaultDbAlias);

                        // Validación segura: null → Data null → mensaje distinto de YES
                        if (RestUserDocuarchi == null ||
                            RestUserDocuarchi.Data == null ||
                            RestUserDocuarchi.Message != "YES")
                        {
                            return new AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestUserDocuarchi?.Message ?? "Error validando usuario DocuArchi.",
                                ErrorMessage = RestUserDocuarchi?.ErrorMessage ?? "Error validando usuario DocuArchi.",
                                Data = null
                            };
                        }
                        IdUsuarioDocuarchi = RestUserDocuarchi.Data.Clave_Usuario;
                       var RestInicioDocuarchi = await _IncioModuloDocuarchiL.IniciaAplicacionDocuarchi(
                            IdUsuarioDocuarchi,
                            defaultDbAlias,
                            true);
                        if (!RestInicioDocuarchi.Success)
                        {
                            return new AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestInicioDocuarchi.Message,
                                ErrorMessage = RestInicioDocuarchi.Message,
                                Data = null
                            };
                        }
                        break;

                    default:
                        return new AppResponse<ValidaUsuarioDTO>
                        {
                            Success = false,
                            Message = $"Tipo módulo no detectado ({TipoModulo})",
                            ErrorMessage = $"Tipo módulo no detectado ({TipoModulo})",
                            Data = null
                        };
                }
               

                // 🧭 3. Consultar estructura de empresa
                var RestEmp = await _EmpresaGestionDocumentalR.SolicitaEstructuraEmpresaPorId(IdEmpresa);
                if (RestEmp.Success != true)
                {
                    return new AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = RestEmp.Message,
                        ErrorMessage = RestEmp.Message,
                        Data = null
                    };
                }
                var _ValidaUsuarioDTO = new ValidaUsuarioDTO
                {
                    TipoModulo = TipoModulo,
                    UsuarioGestion = IdUsuarioGestion,
                    UsuarioWorkflow = IdUsuarioWorkflow,
                    UsuarioDocuarchi = IdUsuarioDocuarchi,
                    DefaultDbAlias = defaultDbAlias,
                    RestUserGestion = RestUserGestion?.Data ?? new object(),
                    Empresa = RestEmp?.Data ?? new object(),
                    DataModulo = Result?.Data ?? new object()
                };
                //sessionHelper.MarcarInicioSesion();
                // ============================================
                //     🔐 Guardar datos en sesión
                // ============================================
                _sesion.EMPRESA_GESTION = RestEmp?.Data.RAZON_SOCIAL_EMPRESA;
                _sesion.GA_IDEMPRESA = RestEmp.Data.ID_EMPRESA;
                _sesion.VALIDA_VISOR_EXPRES = RestEmp?.Data.VALIDA_VISOR_EXPRES;
                
                //_sesion.SESION_STATE = ResultValidaUser.Data.IdModulo;
                //SetSessionValue("SESION_STATE", ResultValidaUser.Data.DataModulo.NOMBRE_MODULO);
                _sesion.TIPOMODULO = TipoModulo;
                
                var duracionSesion = _sessionConfig.IdleTimeout;
                sesionGeneral.InicioSesion = duracionSesion;
                _httpContext.HttpContext.Session.SetString("SesionActiva", "1");
                // ✅ 6. Respuesta exitosa
                return new AppResponse<ValidaUsuarioDTO>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = _ValidaUsuarioDTO
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<ValidaUsuarioDTO>
                {
                    Success = false,
                    Message = $"Error en ValidaUserAplicacion: {ex.Message}",
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }
        public async Task<AppResponse<object>> SolicitaCaraterizacionUsuarioLogueado(string nombreModulo)
        {
            var resultado = new QueryResult<object>();

            try
            {
                switch (nombreModulo)
                {
                    case "GESTOR DOCUMENTAL":
                        {
                            int idUsuarioGestion = sesionGestionDocumental1.GA_IDUSUARIOGESTION;

                            var resultadoGestion = await _remitDestInternoR
                                .SolicitaEstructuraIdUsuarioGestion(
                                    idUsuarioGestion,
                                    _sesion.DefaultDbAlias);

                            return new AppResponse<object>
                            {
                                Success = resultadoGestion.Success,
                                Message = resultadoGestion.Message,
                                ErrorMessage = resultadoGestion.ErrorMessage,
                                Data = resultadoGestion.Data,
                                AuxData = nombreModulo
                            };
                        }

                    case "WORKFLOW DOCUMENTAL":
                        {
                            int idUsuarioWorkflow = sesionWorkflow.Id_Usuario_Workflow;

                            var resultadoWF = await _usuarioWorkflowR
                                .SolicitaEstructuraIdUsuarioWorkflowId(
                                    idUsuarioWorkflow,
                                     sesionWorkflow.DefaultDbAlias);

                            return new AppResponse<object>
                            {
                                Success = resultadoWF.Success,
                                Message = resultadoWF.Message,
                                ErrorMessage = resultadoWF.ErrorMessage,
                                Data = resultadoWF.Data,
                                AuxData = nombreModulo
                            };
                        }

                    case "DOCUARCHI CONTENEDOR":
                        {
                            int idUsuarioDocuarchi = sesionDocuArchi.ID_USUARIO_DOCUARCHI;

                            var resultadoD = await _usuariosDAR
                                .SolicitaEstructuraIdUsuarioDocuarchi(
                                    idUsuarioDocuarchi,
                                    _sesion.DefaultDbAlias);

                            return new AppResponse<object>
                            {
                                Success = resultadoD.Success,
                                Message = resultadoD.Message,
                                ErrorMessage = resultadoD.ErrorMessage,
                                Data = resultadoD.Data,
                                AuxData = nombreModulo
                            };
                        }

                    default:
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = "Módulo no validado " + nombreModulo,
                            ErrorMessage = "Módulo no validado " + nombreModulo,
                            Data = null
                        };
                }
            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error consultando usuario logueado. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1, "IInicioAplicacion.SolicitaCaraterizacionUsuarioLogueado", "")
                };
            }
        }

    }
}


    