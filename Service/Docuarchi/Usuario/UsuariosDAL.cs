using MiApp.Models.Models.Docuarchi.Usuario;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Repository.DataAccess;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Docuarchi.Usuario;
using MiApp.Services.Service.Crypto;
using MiApp.Services.Service.General;

namespace MiApp.Services.Service.Docuarchi.Usuario
{
    public interface IUsuariosDAL
    {
        Task<AppResponse<UsuariosDA>> ValidaUsuarioDocuarchi(string user, string password, string defaultDbAlias);
        Task<AppResponse<UsuariosDA>> ValidaLoginUsuarioDocuarchi(string user, string defaultDbAlias);

    }
   
    public class UsuariosDAL : IUsuariosDAL
    {
        private readonly IUsuariosDAR usuariosDAR;
        private readonly ICryptoHelper cryptoHelper;
        private readonly IGenerycService _GenerycService;
        public UsuariosDAL(IUsuariosDAR usuariosDAR, ICryptoHelper cryptoHelper, IGenerycService generycService)
        {
            this.usuariosDAR = usuariosDAR;
            this.cryptoHelper = cryptoHelper;
            _GenerycService = generycService;
        }

        // --------------------------------------------------------
        // 🔹 Validar usuario DOCUARCHI
        // --------------------------------------------------------
        /// <summary>
        /// 2025-12-04
        /// Miguel Angel Urueta Miranda
        /// </summary>
        /// <param name="user"></param>
        /// <param name="password"></param>
        /// <param name="defaultDbAlias"></param>
        /// <returns></returns>
        public async Task<AppResponse<UsuariosDA>> ValidaUsuarioDocuarchi(string user, string password, string defaultDbAlias)
        {
            var resultado = new QueryResult<UsuariosDA>();

            try
            {
                var result = await usuariosDAR.SolicitaEstructuraUserDocuarchi(user, defaultDbAlias);

                if (result == null || !result.Success || result.Data == null)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = result?.Message ?? "NO_RESULT",
                        ErrorMessage = result?.ErrorMessage ?? result?.Message ?? "NO_RESULT",
                        Data = null,
                        Meta = result.Meta
                    };
                }
                var datos = result.Data;

                // Verificación exacta de usuario
                if (!string.Equals(datos.idusuario, user, StringComparison.Ordinal))
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado.",
                        Data = null
                    };
                }

                // 🔐 Desencriptar contraseña
                var ret = await cryptoHelper.DecryptAutoAsync(datos.pasw_encript, "1234567890!");
                if (ret == null || ret.Success == false)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        ErrorMessage = "Inconsistencia al intentar desencriptar: " + (ret?.Message ?? "sin mensaje"),
                        Data = null,
                        Meta = result.Meta
                    };
                }
                if (string.IsNullOrWhiteSpace(ret.Value))
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "La desencriptación fue exitosa pero no devolvió datos.",
                        ErrorMessage = "La desencriptación fue exitosa pero no devolvió datos.",
                        Data = null,
                        Meta = result.Meta
                    };
                }
                string pwd = ret.Value;

                bool passwordUsuario = _GenerycService.CompararValorExacto(pwd, password);

                if (!passwordUsuario)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Ups, esa contraseña no es válida.",
                        ErrorMessage = "Ups, esa contraseña no es válida.",
                        Data = null,
                        Meta = result.Meta
                    };
                }
               
                // Verificar estado del usuario
                if (datos.EstadoUsuario == 0)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Usuario bloqueado.",
                        Data = null
                    };
                }

                return new AppResponse<UsuariosDA>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = datos
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<UsuariosDA>
                {
                    Success = false,
                    Message = "Error al validar usuario. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1, "UsuariosDAR.ValidaUsuarioDocuarchi", "")
                };
            }
        }
        public async Task<AppResponse<UsuariosDA>> ValidaLoginUsuarioDocuarchi(string user, string defaultDbAlias)
        {
            var resultado = new QueryResult<UsuariosDA>();

            try
            {
                var result = await usuariosDAR.SolicitaEstructuraUserDocuarchi(user, defaultDbAlias);

                if (result == null || !result.Success || result.Data == null)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = result?.Message ?? "NO_RESULT",
                        ErrorMessage = result?.ErrorMessage ?? result?.Message ?? "NO_RESULT",
                        Data = null,
                        Meta = result.Meta
                    };
                }
                var datos = result.Data;

                // Verificación exacta de usuario
                if (!string.Equals(datos.idusuario, user, StringComparison.Ordinal))
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Usuario no encontrado. Verifica mayúsculas y minúsculas.",
                        ErrorMessage = "Usuario no encontrado.",
                        Data = null
                    };
                }

                // Verificar estado del usuario
                if (datos.EstadoUsuario == 0)
                {
                    return new AppResponse<UsuariosDA>
                    {
                        Success = false,
                        Message = "Ups, usuario bloqueado.",
                        ErrorMessage = "Usuario bloqueado.",
                        Data = null
                    };
                }

                return new AppResponse<UsuariosDA>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = datos
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<UsuariosDA>
                {
                    Success = false,
                    Message = "Error al validar usuario. " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null,
                    Meta = AppMetaBuilder.Build(resultado, 1, 1, "UsuariosDAR.ValidaUsuarioDocuarchi", "")
                };
            }
        }
    }
}
