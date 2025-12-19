using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.Usuario;
using MiApp.Repositorio.Account;
using DocuArchiCore.Abstractions.Security;
namespace MiApp.Services.Service.Radicacion.Inicio
{
    public interface IInicioModuloRadicacionL
    {
        Task<AppResponse<object>> IniciaAplicacionRadicacion(int idUsuarioRadicador,string defaultDbAlias);
    }
    public class InicioModuloRadicacionL : IInicioModuloRadicacionL
    {
        private readonly IPerfilarUsuarioRadicadorR _PerfilarUsuarioRadicadorR;
        private readonly ISesionRadicacion _sesion;
        private readonly IGestorModuloR _GestorModuloR;
        public InicioModuloRadicacionL(IPerfilarUsuarioRadicadorR perfilarUsuarioRadicadorR, ISesionRadicacion sesion, IGestorModuloR gestorModuloR)
        {
            _PerfilarUsuarioRadicadorR = perfilarUsuarioRadicadorR;
            _sesion = sesion;
            _GestorModuloR = gestorModuloR;
        }

        public async Task<AppResponse<object>> IniciaAplicacionRadicacion(int idUsuarioRadicador,string defaultDbAlias)
        {
            try
            {
                // ============================================================
                // 1. SOLICITAR PERFIL DEL USUARIO RADICADOR
                // ============================================================
                var rest = await _PerfilarUsuarioRadicadorR.SolicitaPerfilUsuarioRadicador(
                    idUsuarioRadicador, defaultDbAlias);

                if (!rest.Success)
                {
                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "Error al iniciar módulo radicación",
                        ErrorMessage = rest.Message,
                        Data = null
                    };
                }

                
                // ============================================================
                // 2. SOLICITAR CONEXIÓN DEL MÓDULO RADICACIÓN DOCUMENTAL
                // ============================================================
                var restModulo = await _GestorModuloR
                    .SolicitaEstructuraConexionModuloTipo("RADICACION DOCUMENTAL");

                if (!restModulo.Success)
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

                var m = restModulo.Data;

                // ============================================================
                // 3. GUARDAR DATOS DE CONEXIÓN EN SESIÓN TIPADA
                // ============================================================
                _sesion.RA_ID_USUARIO = idUsuarioRadicador;
                _sesion.RA_ID_MODULO = m.ID_MODULO.ToString();
                _sesion.RA_ID_EMPRESA = m.EMPRESA_GESTION_DOCUMENTAL_ID_EMPRESA.ToString();
                _sesion.RA_NOMBRE_MODULO = m.NOMBRE_MODULO;
                _sesion.RA_IP_SERVER_MODULO = m.IP_SERVER_MODULO;
                _sesion.RA_DB_NAME_MODULO = m.DB_NAME_MODULO;
                _sesion.RA_USER_DBMS_MODULO = m.USER_DBMS_MODULO;
                _sesion.RA_TYPE_DBMS_MODULO = m.TYPE_DBMS_MODULO;
                //_sesion.RA_NUMERO_DBMS_CONEX = m.NUMERO_DBMS_CONEX;
                //_sesion.RA_ACTIVA_POOL_DBMS = m.ACTIVA_POOL_DBMS;
                //_sesion.RA_ENCRIPT_PASW = m.ENCRIPT_PASW;
                _sesion.RA_PASW_DBMS_MODULO = m.PASW_DBMS_MODULO;

               

                // ============================================================
                // 5. RESPUESTA FINAL
                // ============================================================
                return new AppResponse<object>
                {
                    Success = true,
                    Message = "YES",
                    ErrorMessage = "YES",
                    Data = null,
                    Meta = null
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error al iniciar módulo radicación: " + ex.Message,
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }

    }
}
