using AutoMapper;
using DocuArchiCore.Abstractions.Security;
using MiApp.DTOs.DTOs.Account;
using MiApp.DTOs.DTOs.Autenticacion;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Account;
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
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.SessionHelper;
using MiApp.Services.Service.Usuario;
using MiApp.Services.Service.Workflow.Inicio;
using MiApp.Services.Service.Workflow.Usuario;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using static System.Runtime.InteropServices.JavaScript.JSType;


namespace MiApp.Services.Service.Account
{
    public interface IInicioSesionL
    {
        Task<AppResponse<ValidaUsuarioDTO>> ValidaUserAplicacion(int IdEmpresa, int IdModulo, string User, string Pasword);
        Task<AppResponse<object>> SolicitaCaraterizacionUsuarioLogueado(string nombreModulo);
        Task<AppResponse<UsuarioAutenticadoDTO>> ValidaUsuarioAplicacion(int IdEmpresa, int IdModulo, string User, string Pasword, GestorModulo resultModulo);
        Task<AppResponse<UsuarioAutenticadoDTO>> ValidaLogin(int IdEmpresa, int IdModulo, string User);
        Task<AppResponses<object>> InicioSesion(int IdModulo, int idUsuario);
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
        private readonly SessionConfigDTO _sessionConfig;
        private readonly IHttpContextAccessor _http;
        private readonly ISesionActualCleaner sesionActualCleaner;
        private readonly ISessionHelperService sessionHelper;
        private readonly IHttpContextAccessor _httpContext;
        private readonly IMapper mapper;
        

        public InicioSesionL(IRemitDestInternoL remitDestInternoL, IEmpresaGestionDocumentalR empresaGestionDocumentalR,
            ISesionActual sesion, ISesionGestionDocumental sesionGestionDocumental,
            IInicioModuloGestorL inicioModuloGestorL, IGestorModuloR gestorModuloR,
            IUsuarioWorkflowL usuarioWorkflowL, IIncioModuloWorkflowL incioModuloWorkflowL,
            IUsuariosDAL usuariosDAL, IInicioModuloDocuarchiL incioModuloDocuarchiL,
            IRemitDestInternoR remitDestInternoR, IUsuarioWorkflowR usuarioWorkflowR,
            IUsuariosDAR usuariosDAR, ISesionGestionDocumental sesionGestionDocumental1,
            ISesionDocuArchi sesionDocuArchi, ISesionWorkflow sesionWorkflow, ISesionGeneral sesionGeneral,
            IHttpContextAccessor contextAccessor, SessionConfigDTO sessionConfig, IHttpContextAccessor http,
            ISesionActualCleaner sesionActualCleaner, ISessionHelperService sessionHelper,
            IHttpContextAccessor httpContext, IMapper mapper)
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
            this.mapper = mapper;
        }
        public async Task<AppResponse<UsuarioAutenticadoDTO>> ValidaLogin(int IdEmpresa, int IdModulo, string User)
        {
            try
            {
                sesionActualCleaner.LimpiarSesionActual();
                UsuarioAutenticadoDTO usuarioAutenticado = null;
                // ===========================
                // 🧭 1. Validar módulo
                // ===========================
                var resultModulo = await _GestorModuloR.SolicitaEstructuraModulo(IdModulo);

                if (resultModulo == null || !resultModulo.Success || resultModulo.Data == null)
                {
                    return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                    {
                        Success = false,
                        Message = resultModulo?.Message ?? "Error validando módulo",
                        ErrorMessage = resultModulo?.Message
                    };
                }

                var modulo = resultModulo.Data;
                var tipoModulo = modulo.TIPO_MODULO;
                var defaultDbAlias = modulo.defaultDbAlias;
                // ===========================
                // 🧭 2. Validar usuario según módulo
                // ===========================
                switch (tipoModulo)
                {
                    case "GESTOR DOCUMENTAL":
                        {
                            var restUser = await _RemitDestInternoL
                                .ValidaLoginUsuarioGestion(User, defaultDbAlias);

                            if (restUser == null || !restUser.Success || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }

                            // ✅ AutoMapper correcto (Entidad → DTO)
                            usuarioAutenticado =
                                mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    case "WORKFLOW DOCUMENTAL":
                        {
                            var restUser = await _UsuarioWorkflowL
                                .ValidaLoginUsuarioWorkflow(User, defaultDbAlias);

                            if (restUser == null || restUser.Message != "YES" || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }
                            // ✅ AutoMapper correcto
                            usuarioAutenticado =
                               mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    case "DOCUARCHI CONTENEDOR":
                        {
                            var restUser = await _UsuariosDAL
                                .ValidaLoginUsuarioDocuarchi(User, defaultDbAlias);

                            if (restUser == null || restUser.Message != "YES" || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }


                            // ⚠️ aquí debes tener mapping UsuariosDA → UsuarioAutenticadoDTO
                            usuarioAutenticado =
                                mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    default:
                        return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                        {
                            Success = false,
                            Message = $"Tipo módulo no soportado ({tipoModulo})"
                        };
                }
                // ===========================
                // ✅ Respuesta final
                // ===========================
                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                {
                    Success = true,
                    Message = "YES",
                    Data = usuarioAutenticado
                };
            }
            catch (Exception ex)
            {
                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                {
                    Success = false,
                    Message = "Error en ValidaLogin",
                    ErrorMessage = ex.Message
                };

            }
        }
        public async Task<AppResponse<UsuarioAutenticadoDTO>> ValidaUsuarioAplicacion(int IdEmpresa,
                                                                                      int IdModulo,
                                                                                      string User,
                                                                                      string Pasword, 
                                                                                      GestorModulo resultModulo)
        {
            try
            {
                //sesionActualCleaner.LimpiarSesionActual();

                UsuarioAutenticadoDTO usuarioAutenticado = null;

                // ===========================
                // 🧭 1. Validar módulo
                // ===========================
                //var resultModulo = await _GestorModuloR.SolicitaEstructuraModulo(IdModulo);

                if ( resultModulo == null)
                {
                    return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                    {
                        Success = false,
                        Message = "La estructura del módulo no contiene datos y no coincide con lo esperado.",
                        ErrorMessage = "La estructura del módulo no contiene datos y no coincide con lo esperado."
                    };
                }

                var modulo = resultModulo;
                var tipoModulo = modulo.TIPO_MODULO;
                var defaultDbAlias = modulo.defaultDbAlias;

                // ===========================
                // 🧭 2. Validar usuario según módulo
                // ===========================
                switch (tipoModulo)
                {
                    case "GESTOR DOCUMENTAL":
                        {
                            var restUser = await _RemitDestInternoL
                                .ValidaUsuarioGestion(User, Pasword, defaultDbAlias);

                            if (restUser == null || !restUser.Success || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }

                           
                            // ✅ AutoMapper correcto (Entidad → DTO)
                            usuarioAutenticado =
                                mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    case "WORKFLOW DOCUMENTAL":
                        {
                            var restUser = await _UsuarioWorkflowL
                                .ValidaUsuarioWorkflow(User, Pasword, defaultDbAlias);

                            if (restUser == null || restUser.Message != "YES" || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }

                            // ✅ AutoMapper correcto
                            usuarioAutenticado =
                               mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    case "DOCUARCHI CONTENEDOR":
                        {
                            var restUser = await _UsuariosDAL
                                .ValidaUsuarioDocuarchi(User, Pasword, defaultDbAlias);

                            if (restUser == null || restUser.Message != "YES" || restUser.Data == null)
                            {
                                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                                {
                                    Success = false,
                                    Message = restUser?.Message ?? "Credenciales inválidas"
                                };
                            }

                            // ⚠️ aquí debes tener mapping UsuariosDA → UsuarioAutenticadoDTO
                            usuarioAutenticado =
                                mapper.Map<UsuarioAutenticadoDTO>(restUser.Data);

                            break;
                        }

                    default:
                        return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                        {
                            Success = false,
                            Message = $"Tipo módulo no soportado ({tipoModulo})"
                        };
                }


                // ===========================
                // ✅ Respuesta final
                // ===========================
                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                {
                    Success = true,
                    Message = "YES",
                    Data = usuarioAutenticado
                };
            }
            catch (Exception ex)
            {
                return new Repository.ErrorController.AppResponse<UsuarioAutenticadoDTO>
                {
                    Success = false,
                    Message = "Error en ValidaUserAplicacion",
                    ErrorMessage = ex.Message
                };
            }
        }
        /// <summary>
        /// Modulo antiguo de validación de usuario no entra en producción se debe levntar una ves entre en 
        /// producción la aplicación
        /// </summary>
        /// <param name="IdEmpresa"></param>
        /// <param name="IdModulo"></param>
        /// <param name="User"></param>
        /// <param name="Pasword"></param>
        /// <returns></returns>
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

                // 2️⃣ Validar que data exista
                if (Result.Data == null)
                {
                    return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = "La estructura del módulo no contiene datos.",
                        ErrorMessage = "Result.data es null.",
                        Data = null
                    };
                }

                // 3️⃣ Validar que el campo TIPO_MODULO exista y no sea vacío
                if (string.IsNullOrWhiteSpace(Result.Data.TIPO_MODULO))
                {
                    return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                    {
                        Success = false,
                        Message = "El módulo no contiene un TIPO_MODULO válido.",
                        ErrorMessage = "Result.data.TIPO_MODULO es null o vacío.",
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
                            // Opcional: manejar caso cuando data viene null o Id = 0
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
                                return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                                {
                                    Success = false,
                                    Message = RestUserGestio_.Message,
                                    ErrorMessage = RestUserGestio_.Message,
                                    Data = null
                                };
                            }
                        }

                        //sesionGestionDocumental.GA_LOGINUSUARIOGESTION = RestUserGestion.data.Login_Usuario;
                        break;

                    case "WORKFLOW DOCUMENTAL":
                        RestUserWorkflow = await _UsuarioWorkflowL.ValidaUsuarioWorkflow(User, Pasword, defaultDbAlias);

                        // Validar respuesta general y que data NO sea null
                        if (RestUserWorkflow == null ||
                            RestUserWorkflow.Message != "YES" ||
                            RestUserWorkflow.Data == null)
                        {
                            return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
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
                            return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestInicioWorkflow.Message,
                                ErrorMessage = RestInicioWorkflow.Message,
                                Data = null
                            };
                        }
                        //IdUsuarioWorkflow = RestUserWorkflow.data.idU_suario;
                        break;

                    case "DOCUARCHI CONTENEDOR":
                        RestUserDocuarchi = await _UsuariosDAL.ValidaUsuarioDocuarchi(User, Pasword, defaultDbAlias);

                        // Validación segura: null → data null → mensaje distinto de YES
                        if (RestUserDocuarchi == null ||
                            RestUserDocuarchi.Data == null ||
                            RestUserDocuarchi.Message != "YES")
                        {
                            return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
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
                            return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                            {
                                Success = false,
                                Message = RestInicioDocuarchi.Message,
                                ErrorMessage = RestInicioDocuarchi.Message,
                                Data = null
                            };
                        }
                        break;

                    default:
                        return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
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
                    return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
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
                //_sesion.EMPRESA_GESTION = RestEmp?.Data.RAZON_SOCIAL_EMPRESA;
                //_sesion.GA_IDEMPRESA = RestEmp.Data.ID_EMPRESA;
                //_sesion.VALIDA_VISOR_EXPRES = RestEmp?.Data.VALIDA_VISOR_EXPRES;

                //_sesion.SESION_STATE = ResultValidaUser.data.IdModulo;
                //SetSessionValue("SESION_STATE", ResultValidaUser.data.DataModulo.NOMBRE_MODULO);
                _sesion.TIPOMODULO = TipoModulo;

                //var duracionSesion = _sessionConfig.IdleTimeout;
                //sesionGeneral.InicioSesion = duracionSesion;
                //_httpContext.HttpContext.Session.SetString("SesionActiva", "1");
                // ✅ 6. Respuesta exitosa
                return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = _ValidaUsuarioDTO
                };
            }
            catch (Exception ex)
            {
                return new Repository.ErrorController.AppResponse<ValidaUsuarioDTO>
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

                            return new Repository.ErrorController.AppResponse<object>
                            {
                                Success = resultadoGestion.success,
                                Message = resultadoGestion.message,
                                ErrorMessage = resultadoGestion.message,
                                Data = resultadoGestion.data,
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

                            return new Repository.ErrorController.AppResponse<object>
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

                            return new Repository.ErrorController.AppResponse<object>
                            {
                                Success = resultadoD.Success,
                                Message = resultadoD.Message,
                                ErrorMessage = resultadoD.ErrorMessage,
                                Data = resultadoD.Data,
                                AuxData = nombreModulo
                            };
                        }

                    default:
                        return new Repository.ErrorController.AppResponse<object>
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
                return new Repository.ErrorController.AppResponse<object>
                {
                    Success = false,
                    Message = "Error consultando usuario logueado. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1, "IInicioAplicacion.SolicitaCaraterizacionUsuarioLogueado", "")
                };
            }
        }
        public async Task<AppResponses<object>> InicioSesion(int IdModulo, int idUsuario)
        {
            try
            {
             
                var Result = await _GestorModuloR.SolicitaEstructuraModulo(IdModulo);
                // 1️⃣ Validar respuesta general
                if (Result == null || Result.Success != true)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = Result?.Message ?? "Imposible encontrar la estructura del modulo",
                        errors = new[]
                        {
                          new  AppError {
                                Message = Result?.Message ?? "Imposible encontrar la estructura del modulo",
                                Type = "ValidaModulo",
                                Field = "IdModulo"
                            }
                        },
                        data = null
                    };
                }

                // 2️⃣ Validar que data exista
                if (Result.Data == null)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = "La estructura del módulo no contiene datos.",
                        errors = new[] { 
                            new  AppError {
                                    Message = "La estructura del módulo no contiene datos.",
                                    Type = "ValidaModulo",
                                    Field = "IdModulo"
                                }
                        },
                        data = null
                    };
                }
                var TipoModulo = Result.Data.TIPO_MODULO;
                var defaultDbAlias= Result.Data.defaultDbAlias;
                var claims = new List<Claim>();
                switch (TipoModulo)
                {
                    case "GESTOR DOCUMENTAL":
                        var RestUserGestion = await _remitDestInternoR.SolicitaEstructuraIdUsuarioGestion(idUsuario, defaultDbAlias);
                        if (RestUserGestion.success != true)
                        {
                            return new DTOs.DTOs.Utilidades.AppResponses<object>
                            {
                                success = false,
                                message = RestUserGestion.message,
                                errors = new[]
                                {
                                  new  AppError {
                                        Message = RestUserGestion.message,
                                        Type = "ValidaUsuario",
                                        Field = "idUsuario"
                                    }
                                },
                                data = null
                            };
                        }
                        if (RestUserGestion.data is null)
                        {
                            return new AppResponses<object>
                            {
                                success = false,
                                message = "Usuario no encontrado.",
                                errors = new[]
                                {
                                  new  AppError {
                                        Message = "Usuario no encontrado.",
                                        Type = "ValidaUsuario",
                                        Field = "idUsuario"
                                    }
                                },
                                data = null
                            };
                        }
                        var RestIniciaGestor = await inicioModuloGestorL.IniciaModuloGestorToken(
                            RestUserGestion.data,
                            defaultDbAlias,
                            IdModulo);
                        if (!RestIniciaGestor.Success)
                        {
                            return new AppResponses<object>
                            {
                                success = false,
                                message = RestIniciaGestor.Message,
                                errors = new[] {
                                   new AppError  {
                                        Message = RestIniciaGestor.Message,
                                        Type = "InicioSesion",
                                        Field = "IniciaModuloGestor"
                                    }
                                }  ,
                                data = null
                            };
                        }else
                        {
                            claims=RestIniciaGestor.Data;
                        }
                        break;

                    case "WORKFLOW DOCUMENTAL":
                        var RestUserWorkflow = await _usuarioWorkflowR.SolicitaEstructuraIdUsuarioWorkflowId(idUsuario, defaultDbAlias);
                        if (!RestUserWorkflow.Success)
                        {
                            return new AppResponses<object>
                            {
                                success = false,
                                message = RestUserWorkflow.Message,
                                errors = new[]
                                {
                                  new  AppError {
                                        Message = RestUserWorkflow.Message,
                                        Type = "ValidaUsuario",
                                        Field = "idUsuario"
                                    }
                                },
                                data = null
                            };
                        }
                        if (RestUserWorkflow.Data is null)
                        {
                             return new AppResponses<object>
                            {
                                success = false,
                                message = "Usuario no encontrado.",
                                errors = new[]
                                {
                                  new  AppError {
                                        Message = "Usuario no encontrado.",
                                        Type = "ValidaUsuario",
                                        Field = "idUsuario"
                                    }
                                },
                                data = null
                            };
                        }
                        var RestIniciaWF = await _IncioModuloWorkflowL.IniciaModuloWorkflowToken(
                            RestUserWorkflow.Data.idU_suario,
                            defaultDbAlias,
                            true,
                            Result.Data,
                            true,
                            "");
                        if (!RestIniciaWF.Success)
                        {
                            return new AppResponses<object>
                            {
                                success = false,
                                message = RestIniciaWF.Message,
                                errors = new[] {
                                   new AppError  {
                                        Message = RestIniciaWF.Message,
                                        Type = "InicioSesion",
                                        Field = "IniciaModuloWorkflow"
                                    }
                                },
                                data = null
                            };
                        }
                        else {
                            claims = RestIniciaWF.Data;
                        }
                            break;
                        default:
                        return new AppResponses<object>
                        {
                            success = false,
                            message = $"Tipo módulo no detectado ({TipoModulo})",
                            errors = new[] {
                                   new AppError  {
                                        Message = $"Tipo módulo no detectado ({TipoModulo})",
                                        Type = "ValidaModulo",
                                        Field = "TipoModulo"
                                    }
                                }  ,
                            data = null
                        };
                }


                return new AppResponses<object>
                {
                    success = true,
                    message = "Sesión iniciada correctamente correctamente.",
                    errors = [],
                    data  = claims
                            .Where(c => c.Type == DocuArchiClaimTypes.permisos)
                            .Select(c => c.Value)
                            .Distinct()
                            .ToList()

                };
            }
            catch (Exception ex)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Error iniciando sesión. " + ex.Message,
                    errors = new[] {
                        new  AppError {
                                    Message = ex.Message,
                                    Type = "InicioSesion",
                                    Field = "Exception"
                           }
                    } ,
                    data = null
                };
            }
        }
    }
}


    