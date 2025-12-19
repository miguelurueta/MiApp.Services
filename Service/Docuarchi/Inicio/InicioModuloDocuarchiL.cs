using MiApp.Repositorio.Account;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Docuarchi.Grupo;
using MiApp.Repository.Repositorio.Docuarchi.Usuario;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;
using MiApp.Services.Service.DateHelper;
using MiApp.Services.Service.SessionHelper;
using MiApp.Services.Service.Usuario;
using Microsoft.AspNetCore.Http;
using DocuArchiCore.Abstractions.Security;
namespace MiApp.Services.Service.Docuarchi.Inicio
{
    public interface IInicioModuloDocuarchiL {
        Task<AppResponse<object>> IniciaAplicacionDocuarchi(int IdUsuarioDocuarchi,
            string DefaultDbAlias,
            bool registraLog);
    }
    public class InicioModuloDocuarchiL : IInicioModuloDocuarchiL
    {
        private readonly IUsuariosDAR usuariosDAR;
        private readonly IRelacionUsuGrupR _relacionUsuGrupR;
        private readonly IGestorModuloR _gestorModuloR;
        private readonly IRemitDestInternoR _remitDestInternoR;
        private readonly IRemitDestInternoPerfilProduccionR remitDestInternoPerfilProduccionR;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IIpHelper ipHelper;
        private readonly IDateHelper dateHelper;
        private readonly ILogUsuarioDR _logUsuarioDR;
        private readonly ISesionDocuArchi  sesionDocuArchi;
        private readonly ISesionActual sesionActual;
        public InicioModuloDocuarchiL(IUsuariosDAR usuariosDAR, IRelacionUsuGrupR relacionUsuGrupR, IGestorModuloR gestorModuloR, IRemitDestInternoR remitDestInternoR, IRemitDestInternoPerfilProduccionR remitDestInternoPerfilProduccionR, IHttpContextAccessor httpContextAccessor, IDateHelper dateHelper, IIpHelper ipHelper, ILogUsuarioDR logUsuarioDR, ISesionDocuArchi sesionDocuArchi, ISesionActual sesionActual)
        {
            this.usuariosDAR = usuariosDAR;
            _relacionUsuGrupR = relacionUsuGrupR;
            _gestorModuloR = gestorModuloR;
            _remitDestInternoR = remitDestInternoR;
            this.remitDestInternoPerfilProduccionR = remitDestInternoPerfilProduccionR;
            _httpContextAccessor = httpContextAccessor;
            this.dateHelper = dateHelper;
            this.ipHelper = ipHelper;
            _logUsuarioDR = logUsuarioDR;
            this.sesionDocuArchi = sesionDocuArchi;
            this.sesionActual = sesionActual;
        }

        public async Task<AppResponse<object>> IniciaAplicacionDocuarchi(int IdUsuarioDocuarchi,
            string DefaultDbAlias,
            bool registraLog) {
            try {
                var rest = await usuariosDAR.SolicitaEstructuraIdUsuarioDocuarchi(IdUsuarioDocuarchi, DefaultDbAlias);
                if (!rest.Success || rest.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = rest.Message,
                        ErrorMessage = rest.ErrorMessage,
                        Data = null,
                        Meta = rest.Meta
                    };
                }

                // --------------------------------------------------------------------
                // 3️⃣ Obtener relación Usuario → Grupo Docuarchi
                // --------------------------------------------------------------------
                var restUsuarioGrupo = await _relacionUsuGrupR
                    .SolicitaRelacionUsuarioGrupo(IdUsuarioDocuarchi, DefaultDbAlias);

                int idGrupoDocuarchi = 0;

                if (!restUsuarioGrupo.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restUsuarioGrupo.Message,
                        ErrorMessage = restUsuarioGrupo.ErrorMessage,
                        Data = null,
                        Meta = restUsuarioGrupo.Meta
                    };
                }
                if (restUsuarioGrupo.Message != "NO_RECORD_FOUND" && restUsuarioGrupo.Data != null)
                {
                    idGrupoDocuarchi = restUsuarioGrupo.Data.GRUPOS_DA_Clave_Grupo;
                }

                // --------------------------------------------------------------------
                // 4️⃣ Obtener la estructura del módulo DocuArchi
                // --------------------------------------------------------------------
                var restModulo = await _gestorModuloR
                    .SolicitaEstructuraConexionModuloTipo("DOCUARCHI CONTENEDOR");

                if (!restModulo.Success || restModulo.Data == null)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = restModulo.Message,
                        ErrorMessage = restModulo.ErrorMessage,
                        Data = null,
                        Meta = restModulo.Meta
                    };
                }
                // --------------------------------------------------------------------
                // 5️⃣ Registrar log si aplica
                // --------------------------------------------------------------------
                if (registraLog)
                {
                    var remit = await _remitDestInternoR
                        .SolicitaRelacionUsuarioDocuarchiGestion(IdUsuarioDocuarchi, DefaultDbAlias);

                    if (!remit.Success || remit.Data == null)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = remit.Message,
                            ErrorMessage = remit.ErrorMessage,
                            Data = null,
                            Meta = remit.Meta
                        };
                    }

                    var permisos = await remitDestInternoPerfilProduccionR
                        .AsignaPermisosPerfilUsuarioGestion(remit.Data.Id_Remit_Dest_Int, DefaultDbAlias);

                    if (!permisos.Success)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = "No fue posible asignar permisos al usuario de gestión para el módulo DocuArchi.",
                            ErrorMessage = permisos.ErrorMessage,
                            Data = null,
                            Meta = permisos.Meta
                        };
                    }
                    string IpUsuario = ipHelper.ObtenerDireccionIP(_httpContextAccessor.HttpContext);
                    var resultado = await dateHelper.FormateaFechaAsync();
                    if (resultado.Estado != "YES")
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = resultado.Estado,
                            ErrorMessage = resultado.Estado,
                            Data = null
                        };
                    }
                    var ret = await _logUsuarioDR
                        .RegistraLogUsuarioDocuarchi(IdUsuarioDocuarchi, DefaultDbAlias, IpUsuario, resultado.FechaDateTIME, "");

                    if (!ret.Success)
                    {
                        return new AppResponse<object>
                        {
                            Success = false,
                            Message = ret.Message,
                            ErrorMessage = ret.ErrorMessage,
                            Data = ret.Data,
                            Meta = ret.Meta
                        };
                    }
                    sesionActual.DefaultDbAlias= restModulo.Data.defaultDbAlias;
                }

                sesionDocuArchi.DA_gruposusu = idGrupoDocuarchi;
                sesionDocuArchi.DA_Login_Usuario = rest.Data.idusuario;
                sesionDocuArchi.ID_USUARIO_DOCUARCHI = IdUsuarioDocuarchi;
                sesionDocuArchi.DA_ID_MODULO = restModulo.Data.ID_MODULO.ToString();
                sesionDocuArchi.DA_NOMBRE_MODULO = restModulo.Data.NOMBRE_MODULO;
                sesionDocuArchi.DA_ID_EMPRESA = restModulo.Data.EMPRESA_GESTION_DOCUMENTAL_ID_EMPRESA.ToString();
                // --------------------------------------------------------------------
                // 7️⃣ Retorno final
                // --------------------------------------------------------------------
                return new AppResponse<object>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = null
                };

            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error registrando log usuario docuarchi: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }
    }
}
