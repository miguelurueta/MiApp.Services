using Microsoft.AspNetCore.Http;
using MiApp.Repository.ErrorController;
using System.Globalization;
using DocuArchiCore.Abstractions.Security;
using MiApp.DTOs.DTOs.Account;

namespace MiApp.Services.Service.SessionHelper
{
    public interface ISessionHelperService
    {
        bool IsSessionActive();
        void ClearSessionValue(string key);
        void ClearAllSession();

        int GetRemainingSeconds();
        Task<AppResponse<object>> IsSessionTimedOut();
        Task<AppResponse<object>> CerrarSesion();
    }

    public class SessionHelperService : ISessionHelperService
    {
        private readonly IHttpContextAccessor _httpContext;
        private readonly ISesionActual _sesionActual;
        private readonly SessionConfigDTO _sessionConfig;
        private readonly ISesionActualCleaner _cleaner;
        private const string UltimoAccesoKey = "Sesion_UltimoAcceso";

        public SessionHelperService(
            IHttpContextAccessor httpContext,
            ISesionActual sesionActual,
            SessionConfigDTO sessionConfig,
            ISesionActualCleaner cleaner)
        {
            _httpContext = httpContext;
            _sesionActual = sesionActual;
            _sessionConfig = sessionConfig;
            _cleaner = cleaner;
        }

        // -------------------------------------------------------------
        // ✅ Valida si la sesión está activa
        // -------------------------------------------------------------
        public bool IsSessionActive()
        {
            var ctx = _httpContext.HttpContext;
            return ctx != null && ctx.Session != null && ctx.Session.IsAvailable;
        }

        // -------------------------------------------------------------
        // ✅ Segundos restantes según Sesion_UltimoAcceso
        // -------------------------------------------------------------
        public int GetRemainingSeconds()
        {
            if (!IsSessionActive())
                return 0;

            var ctx = _httpContext.HttpContext!;
            var raw = ctx.Session.GetString(UltimoAccesoKey);

            if (string.IsNullOrEmpty(raw))
                return 0;

            if (!DateTime.TryParse(raw, null, DateTimeStyles.RoundtripKind, out var last))
                return 0; // algo raro en el formato

            var elapsed = (DateTime.UtcNow - last).TotalSeconds;
            var total = _sessionConfig.IdleTimeoutMinutes * 60;
            var restante = total - elapsed;

            return restante <= 0 ? 0 : (int)restante;
        }

        // -------------------------------------------------------------
        // ✅ Limpiar variable específica
        // -------------------------------------------------------------
        public void ClearSessionValue(string key)
        {
            if (!IsSessionActive()) return;
            _httpContext.HttpContext!.Session.Remove(key);
        }

        // -------------------------------------------------------------
        // ✅ Limpiar TODA la sesión
        // -------------------------------------------------------------
        public void ClearAllSession()
        {
            if (!IsSessionActive()) return;
            _httpContext.HttpContext!.Session.Clear();
        }

        // -------------------------------------------------------------
        // ✅ Validar si la sesión ya expiró (sin renovarla)
        // -------------------------------------------------------------
        public async Task<AppResponse<object>> IsSessionTimedOut()
        {
            try
            {
                if (!IsSessionActive())
                {
                    _cleaner.LimpiarSesionActual();

                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "Sesión expirada (sin HttpContext).",
                        ErrorMessage = "NO_CONTEXT",
                        Data = null
                    };
                }

                var restante = GetRemainingSeconds();

                if (restante <= 0)
                {
                    _cleaner.LimpiarSesionActual();

                    return new AppResponse<object>
                    {
                        Success = false,
                        Message = "Sesión expirada",
                        ErrorMessage = "TIMEOUT",
                        Data = null
                    };
                }

                return new AppResponse<object>
                {
                    Success = true,
                    Message = "OK",
                    Data = new { restante }
                };
            }
            catch (Exception ex)
            {
                _cleaner.LimpiarSesionActual();

                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error interno en validación de sesión.",
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }

        // -------------------------------------------------------------
        // ✅ Cerrar Sesión desde backend
        // -------------------------------------------------------------
        public async Task<AppResponse<object>> CerrarSesion()
        {
            try
            {
                if (IsSessionActive())
                {
                    var ctx = _httpContext.HttpContext!;

                    ctx.Session.Clear();
                    ctx.Response.Cookies.Delete(".AspNetCore.Session");
                    ctx.Response.Cookies.Delete(".AspNetCore.Cookies");
                }

                _cleaner.LimpiarSesionActual();

                return new AppResponse<object>
                {
                    Success = true,
                    Message = "Sesión cerrada correctamente.",
                    ErrorMessage = "",
                    Data = null
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<object>
                {
                    Success = false,
                    Message = "Error al cerrar sesión.",
                    ErrorMessage = ex.Message,
                    Data = null
                };
            }
        }
    }
}


