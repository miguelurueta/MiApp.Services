using MiApp.Repository.Repositorio.Account;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Repository.DataAccess;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Crypto;
using MiApp.Services.Service.DateHelper;
using MiApp.Services.Service.General;
using DocuArchiCore.Abstractions.Security;
namespace MiApp.Services.Service.Usuario
{
    public interface IRemitDestInternoL
    {
        Task<AppResponse<RemitDestInterno>> ValidaUsuarioGestion(string user, string password, string defaultDbAlias);
        Task<AppResponse<RemitDestInterno>> ValidaLoginUsuarioGestion(string user, string defaultDbAlias);
    }
    public class RemitDestInternoL : IRemitDestInternoL
    {
        private readonly IRemitDestInternoR _RemitDestInternoR;
        private readonly IEntidadBuilder _EntidadBuilder;
        private readonly IDapperCrudEngine _DaperCrudEngine;
        private readonly IGenerycService _GenerycService;
        private readonly ICryptoHelper _CryptoHelper;
        private readonly IDateHelper _DateHelper;
        private readonly ISesionActual _sesion;
        public RemitDestInternoL(IEntidadBuilder entidadBuilder, IDapperCrudEngine daperCrudEngine, IRemitDestInternoR remitDestInternoR, IGenerycService generycService, ICryptoHelper cryptoHelper, IDateHelper dateHelper, ISesionActual sesion)
        {
            _EntidadBuilder = entidadBuilder;
            _DaperCrudEngine = daperCrudEngine;
            _RemitDestInternoR = remitDestInternoR;
            _GenerycService = generycService;
            _CryptoHelper = cryptoHelper;
            _DateHelper = dateHelper;
            _sesion = sesion;
        }
        /// <summary>
        /// Mpdulo viejo
        /// </summary>
        /// <param name="user"></param>
        /// <param name="password"></param>
        /// <param name="defaultDbAlias"></param>
        /// <returns></returns>
        public async Task<AppResponse<RemitDestInterno>> ValidaUsuarioGestion(string user,
                                                                          string password,
                                                                             string defaultDbAlias)
        {
            var Resultado = new QueryResult<RemitDestInterno>();
            try
            {
                var result = await _RemitDestInternoR.SolicitaEstructuraUserGestion(user, defaultDbAlias);
                if (!result.success)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = result.message,
                        ErrorMessage = result.message,
                        Data = null
                    };
                }
                // Comparación exacta respetando mayúsculas/minúsculas
                var usuarioExacto = _GenerycService.CompararValorExacto(result.data.Login_Usuario, user);
                if (!usuarioExacto)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        Data = null,
                    };
                }

                var ret = await _CryptoHelper.DecryptAutoAsync(result.data.Pasw_Encript, "1234567890!");
                if (ret == null || ret.Success == false)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        ErrorMessage = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        Data = null
                    };
                }

                // Validación adicional (por seguridad)
                if (string.IsNullOrWhiteSpace(ret.Value))
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "La desencriptación fue exitosa pero no devolvió datos.",
                        ErrorMessage = "La desencriptación fue exitosa pero no devolvió datos.",
                        Data = null
                    };
                }

                string pwd = ret.Value;

                bool passwordUsuario = _GenerycService.CompararValorExacto(pwd, password);

                if (!passwordUsuario)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Ups, esa contraseña no es válida.",
                        ErrorMessage = "Ups, esa contraseña no es válida.",
                        Data = null,
                    };
                }

                if (result.data.Estado_Usuario == 0)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Ups, usuario bloqueado.",
                        Data = null
                    };
                }

                var resultadoFecha = await _DateHelper.FormateaFechaFrameAsync(DateTime.Now);
                if (resultadoFecha.Item2 != "YES")
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = resultadoFecha.Item2,
                        ErrorMessage = resultadoFecha.Item2,
                        Data = null
                    };
                }

                string fechaNow = resultadoFecha.Item1;
                string fechaServidor = "";

                if (result.data.Fecha_Limite_Acceso.HasValue)
                {
                    var restFecha = await _DateHelper.FormateaFechabBsdAsync(result.data.Fecha_Limite_Acceso);

                    if (restFecha.Item2 != "YES")
                    {
                        return new AppResponse<RemitDestInterno>
                        {
                            Success = false,
                            Message = restFecha.Item2,
                            ErrorMessage = restFecha.Item2,
                            Data = null,
                        };
                    }

                    fechaServidor = restFecha.Item1;

                    var restVald = await _DateHelper.EsFechaMenorAsync(fechaServidor, fechaNow);
                    bool esMenor = restVald.Item1;
                    string mensaje = restVald.Item2;

                    if (mensaje == "YES")
                    {
                        if (esMenor)
                        {
                            return new AppResponse<RemitDestInterno>
                            {
                                Success = false,
                                Message = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                ErrorMessage = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                Data = null
                            };
                        }
                    }
                    else
                    {
                        return new AppResponse<RemitDestInterno>
                        {
                            Success = false,
                            Message = mensaje,
                            ErrorMessage = mensaje,
                            Data = null
                        };
                    }
                }

                return new AppResponse<RemitDestInterno>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = result.data
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<RemitDestInterno>
                {
                    Success = false,
                    Message = "Error al validar usuario. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(Resultado, 1, 1, "GestorModuloR.ValidaUsuarioGestion", "")
                };
            }
        }

        public async Task<AppResponse<RemitDestInterno>> ValidaLoginUsuarioGestion(string user,
                                                                                   string defaultDbAlias)
        {
            var Resultado = new QueryResult<RemitDestInterno>();
            try
            {
                var result = await _RemitDestInternoR.SolicitaEstructuraUserGestion(user, defaultDbAlias);
                if (!result.success)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = result.message,
                        ErrorMessage = result.message,
                        Data = null
                    };
                }
                // Comparación exacta respetando mayúsculas/minúsculas
                var usuarioExacto = _GenerycService.CompararValorExacto(result.data.Login_Usuario, user);
                if (!usuarioExacto)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        Data = null
                    };
                }
                if (result.data.Estado_Usuario == 0)
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Ups, usuario bloqueado.",
                        Data = null
                    };
                }

                var resultadoFecha = await _DateHelper.FormateaFechaFrameAsync(DateTime.Now);
                if (resultadoFecha.Item2 != "YES")
                {
                    return new AppResponse<RemitDestInterno>
                    {
                        Success = false,
                        Message = resultadoFecha.Item2,
                        ErrorMessage = resultadoFecha.Item2,
                        Data = null
                    };
                }

                string fechaNow = resultadoFecha.Item1;
                string fechaServidor = "";

                if (result.data.Fecha_Limite_Acceso.HasValue)
                {
                    var restFecha = await _DateHelper.FormateaFechabBsdAsync(result.data.Fecha_Limite_Acceso);

                    if (restFecha.Item2 != "YES")
                    {
                        return new AppResponse<RemitDestInterno>
                        {
                            Success = false,
                            Message = restFecha.Item2,
                            ErrorMessage = restFecha.Item2,
                            Data = null
                        };
                    }

                    fechaServidor = restFecha.Item1;

                    var restVald = await _DateHelper.EsFechaMenorAsync(fechaServidor, fechaNow);
                    bool esMenor = restVald.Item1;
                    string mensaje = restVald.Item2;

                    if (mensaje == "YES")
                    {
                        if (esMenor)
                        {
                            return new AppResponse<RemitDestInterno>
                            {
                                Success = false,
                                Message = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                ErrorMessage = "El usuario tiene acceso válido hasta " + restFecha.Item1,
                                Data = null
                            };
                        }
                    }
                    else
                    {
                        return new AppResponse<RemitDestInterno>
                        {
                            Success = false,
                            Message = mensaje,
                            ErrorMessage = mensaje,
                            Data = null
                        };
                    }
                }

                return new AppResponse<RemitDestInterno>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = result.data
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<RemitDestInterno>
                {
                    Success = false,
                    Message = "Error al validar usuario. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(Resultado, 1, 1, "GestorModuloR.ValidaUsuarioGestion", "")
                };
            }
        }


    }
}


  