using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Repository.DataAccess;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Workflow.usuario;
using MiApp.Services.Service.Crypto;
using MiApp.Services.Service.DateHelper;
using MiApp.Services.Service.General;
namespace MiApp.Services.Service.Workflow.Usuario
{

    public interface IUsuarioWorkflowL
    {
        Task<AppResponse<UsuarioWorkflow>> ValidaUsuarioWorkflow(
            string user,
            string password,
            string defaultDbAlias);
        Task<AppResponse<UsuarioWorkflow>> ValidaLoginUsuarioWorkflow(
            string user, string defaultDbAlias);
    }
    public class UsuarioWorkflowL : IUsuarioWorkflowL
    {
       
        private readonly  IUsuarioWorkflowR usuarioWorkflowR;
        private readonly  IGenerycService generycService;
        private readonly  ICryptoHelper cryptoHelper;
        private readonly  IGenerycService generalService;
        private readonly  IDateHelper dateHelper;
        public UsuarioWorkflowL(IUsuarioWorkflowR usuarioWorkflowR, IGenerycService generycService, ICryptoHelper cryptoHelper, IGenerycService generalService, IDateHelper dateHelper)
        {
            this.usuarioWorkflowR = usuarioWorkflowR;
            this.generycService = generycService;
            this.cryptoHelper = cryptoHelper;
            this.generalService = generalService;
            this.dateHelper = dateHelper;
        }

        public async Task<AppResponse<UsuarioWorkflow>> ValidaUsuarioWorkflow(
            string user,
            string password,
            string defaultDbAlias)
        {
            var resultado = new QueryResult<object>();
            try
            {
                // ============================================================
                // 1️⃣ CONSULTAR USUARIO WORKFLOW
                // ============================================================
                var result = await usuarioWorkflowR.SolicitaEstructuraUserWorkflow(user, defaultDbAlias);

                // ============================================================
                // 1️⃣ Validar que el repositorio respondió correctamente
                // ============================================================
                if (result == null ||
                    !result.Success ||
                    result.Data == null)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = result?.Message ?? "Error: No se recibió una estructura de usuario válida.",
                        ErrorMessage = result?.ErrorMessage ?? "DATA_NULL",
                        Data = null,
                        Meta = result?.Meta
                    };
                }
                
                // ============================================================
                // 2️⃣ Validar que la propiedad login_Usuario existe y NO es null
                // ============================================================
                if (string.IsNullOrWhiteSpace(result.Data.login_Usuario))
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "El usuario encontrado no posee un login válido.",
                        ErrorMessage = "LOGIN_NULL",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                // ============================================================
                // 3️⃣ Comparación exacta del usuario
                // ============================================================
                var usuarioExacto = generycService.CompararValorExacto(result.Data.login_Usuario, user);

                if (!usuarioExacto)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                var ret = await cryptoHelper.DecryptAutoAsync(result.Data.pasw_encript, "1234567890!");
                if (ret == null || ret.Success == false)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        ErrorMessage = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        Data = null,
                        Meta = result.Meta
                    };
                }

                // Validación adicional (por seguridad)
                if (string.IsNullOrWhiteSpace(ret.Value))
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "La desencriptación fue exitosa pero no devolvió datos.",
                        ErrorMessage = "La desencriptación fue exitosa pero no devolvió datos.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                string pwd = ret.Value;

                bool passwordUsuario = generalService.CompararValorExacto(pwd, password);

                if (!passwordUsuario)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Ups, esa contraseña no es válida.",
                        ErrorMessage = "Ups, esa contraseña no es válida.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                if (result.Data.ESTADO_USUARIO == 0)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Ups, usuario bloqueado.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                var resultadoFecha = await dateHelper.FormateaFechaFrameAsync(DateTime.Now);
                if (resultadoFecha.Item2 != "YES")
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = resultadoFecha.Item2,
                        ErrorMessage = resultadoFecha.Item2,
                        Data = null,
                        Meta = result.Meta
                    };
                }
                string fechaNow = resultadoFecha.Item1;
                string fechaServidor = "";

                if (result.Data.fecha_limite_acceso.HasValue)
                {
                    var restFecha = await dateHelper.FormateaFechabBsdAsync(result.Data.fecha_limite_acceso);

                    if (restFecha.Item2 != "YES")
                    {
                        return new AppResponse<UsuarioWorkflow>
                        {
                            Success = false,
                            Message = restFecha.Item2,
                            ErrorMessage = restFecha.Item2,
                            Data = null,
                            Meta = result.Meta
                        };
                    }

                    fechaServidor = restFecha.Item1;
                    var restVald = await dateHelper.EsFechaMenorAsync(fechaServidor, fechaNow);
                    bool esMenor = restVald.Item1;
                    string mensaje = restVald.Item2;

                    if (mensaje == "YES")
                    {
                        if (esMenor)
                        {
                            return new AppResponse<UsuarioWorkflow>
                            {
                                Success = false,
                                Message = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                ErrorMessage = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                Data = null,
                                Meta = result.Meta
                            };
                        }
                    }
                    else
                    {
                        return new AppResponse<UsuarioWorkflow>
                        {
                            Success = false,
                            Message = mensaje,
                            ErrorMessage = mensaje,
                            Data = null,
                            Meta = result.Meta
                        };
                    }
                }


                // ============================================================
                // 6️⃣ RETORNO FINAL — TODO OK result.data.idU_suario
                // ============================================================
                return new AppResponse<UsuarioWorkflow>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = result.Data,
                    Meta = result.Meta
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<UsuarioWorkflow>
                {
                    Success = false,
                    Message = "Error al validar usuario workflow. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1,
                            "UsuarioWorkflowR.ValidaUsuarioWorkflow", "")
                };
            }
        }
        public async Task<AppResponse<UsuarioWorkflow>> ValidaLoginUsuarioWorkflow(
            string user,string defaultDbAlias)
        {
            var resultado = new QueryResult<object>();
            try
            {
                // ============================================================
                // 1️⃣ CONSULTAR USUARIO WORKFLOW
                // ============================================================
                var result = await usuarioWorkflowR.SolicitaEstructuraUserWorkflow(user, defaultDbAlias);

                // ============================================================
                // 1️⃣ Validar que el repositorio respondió correctamente
                // ============================================================
                if (result == null ||
                    !result.Success ||
                    result.Data == null)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = result?.Message ?? "Error: No se recibió una estructura de usuario válida.",
                        ErrorMessage = result?.ErrorMessage ?? "DATA_NULL",
                        Data = null,
                        Meta = result?.Meta
                    };
                }

                // ============================================================
                // 2️⃣ Validar que la propiedad login_Usuario existe y NO es null
                // ============================================================
                if (string.IsNullOrWhiteSpace(result.Data.login_Usuario))
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "El usuario encontrado no posee un login válido.",
                        ErrorMessage = "LOGIN_NULL",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                // ============================================================
                // 3️⃣ Comparación exacta del usuario
                // ============================================================
                var usuarioExacto = generycService.CompararValorExacto(result.Data.login_Usuario, user);

                if (!usuarioExacto)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

               

                

                if (result.Data.ESTADO_USUARIO == 0)
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Ups, usuario bloqueado.",
                        Data = null,
                        Meta = result.Meta
                    };
                }

                var resultadoFecha = await dateHelper.FormateaFechaFrameAsync(DateTime.Now);
                if (resultadoFecha.Item2 != "YES")
                {
                    return new AppResponse<UsuarioWorkflow>
                    {
                        Success = false,
                        Message = resultadoFecha.Item2,
                        ErrorMessage = resultadoFecha.Item2,
                        Data = null,
                        Meta = result.Meta
                    };
                }
                string fechaNow = resultadoFecha.Item1;
                string fechaServidor = "";

                if (result.Data.fecha_limite_acceso.HasValue)
                {
                    var restFecha = await dateHelper.FormateaFechabBsdAsync(result.Data.fecha_limite_acceso);

                    if (restFecha.Item2 != "YES")
                    {
                        return new AppResponse<UsuarioWorkflow>
                        {
                            Success = false,
                            Message = restFecha.Item2,
                            ErrorMessage = restFecha.Item2,
                            Data = null,
                            Meta = result.Meta
                        };
                    }

                    fechaServidor = restFecha.Item1;
                    var restVald = await dateHelper.EsFechaMenorAsync(fechaServidor, fechaNow);
                    bool esMenor = restVald.Item1;
                    string mensaje = restVald.Item2;

                    if (mensaje == "YES")
                    {
                        if (esMenor)
                        {
                            return new AppResponse<UsuarioWorkflow>
                            {
                                Success = false,
                                Message = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                ErrorMessage = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                Data = null,
                                Meta = result.Meta
                            };
                        }
                    }
                    else
                    {
                        return new AppResponse<UsuarioWorkflow>
                        {
                            Success = false,
                            Message = mensaje,
                            ErrorMessage = mensaje,
                            Data = null,
                            Meta = result.Meta
                        };
                    }
                }


                // ============================================================
                // 6️⃣ RETORNO FINAL — TODO OK result.data.idU_suario
                // ============================================================
                return new AppResponse<UsuarioWorkflow>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = result.Data,
                    Meta = result.Meta
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<UsuarioWorkflow>
                {
                    Success = false,
                    Message = "Error al validar usuario workflow. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1,
                            "UsuarioWorkflowR.ValidaUsuarioWorkflow", "")
                };
            }
        }
    }
}

