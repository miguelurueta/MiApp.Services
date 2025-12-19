using Microsoft.AspNetCore.Http;
using MiApp.Repository.ErrorController;
using System;
using System.Globalization;
using System.Threading.Tasks;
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


//using DocuArchiCore.Abstractions.Security;
//using MiApp.DTOs.DTOs.Account;
//using MiApp.Repository.ErrorController;
//using Microsoft.AspNetCore.Http;
//using Microsoft.AspNetCore.Http.Extensions;
//using Microsoft.AspNetCore.Session;
//using System.Globalization;

//namespace MiApp.Services.Service.SessionHelper
//{
//    public interface ISessionHelperService
//    {
//        bool IsSessionActive();
//        void ClearSessionValue(string key);
//        void ClearAllSession();
//        Task<AppResponse<object>> IsSessionTimedOut();
//        Task<AppResponse<object>> CerrarSesion();
//        int GetRemainingSeconds();
//        void MarcarInicioSesion();
//        void ActualizarUltimoAcceso();

//    }
//    public class SessionHelperService : ISessionHelperService
//    {
//        private readonly IHttpContextAccessor _httpContext;
//        private readonly ISesionActual _sesionActual;
//        private readonly ISesionActualCleaner _cleaner;
//        private readonly SessionConfigDTO _config;
//        public SessionHelperService(IHttpContextAccessor httpContext, ISesionActual sesionActual, ISesionActualCleaner cleaner, SessionConfigDTO config)
//        {
//            _httpContext = httpContext;
//            _sesionActual = sesionActual;
//            _cleaner = cleaner;
//            _config = config;
//        }

//        // -------------------------------------------------------------
//        // ✅ Valida si la sesión está activa
//        // -------------------------------------------------------------
//        public bool IsSessionActive()
//        {
//            return _httpContext?.HttpContext != null &&
//                   _httpContext.HttpContext.Session != null;
//        }


//        // -------------------------------------------------------------
//        // ✅ Marcar inicio de sesión (llamar DESPUÉS del login ok)
//        // -------------------------------------------------------------
//        public void MarcarInicioSesion()
//        {
//            if (!IsSessionActive())
//                return;

//            var ctx = _httpContext.HttpContext!;
//            var now = DateTime.UtcNow;

//            // Guardas el momento de inicio
//            ctx.Session.SetString("Sesion_UltimoAcceso", now.ToString("o", CultureInfo.InvariantCulture));

//            // También puedes guardar la marca en SesionActual si quieres
//            _sesionActual.InicioSesion = (int)now.Ticks;
//        }
//        // -------------------------------------------------------------
//        // ✅ Actualizar el último acceso (renovar sliding expiration)
//        // -------------------------------------------------------------
//        public void ActualizarUltimoAcceso()
//        {
//            if (!IsSessionActive())
//                return;

//            var ctx = _httpContext.HttpContext!;
//            var now = DateTime.UtcNow;
//            ctx.Session.SetString("Sesion_UltimoAcceso", now.ToString("o", CultureInfo.InvariantCulture));
//        }

//        // -------------------------------------------------------------
//        // ✅ Limpiar variable específica
//        // -------------------------------------------------------------
//        public void ClearSessionValue(string key)
//        {
//            if (IsSessionActive())
//                _httpContext.HttpContext.Session.Remove(key);
//        }

//        // -------------------------------------------------------------
//        // ✅ Limpiar TODA la sesión
//        // -------------------------------------------------------------
//        public void ClearAllSession()
//        {
//            if (IsSessionActive())
//                _httpContext.HttpContext.Session.Clear();
//        }

//        // -------------------------------------------------------------
//        // ✅ Validar si la sesión caducó
//        // -------------------------------------------------------------
//        public async Task<AppResponse<object>> IsSessionTimedOut()
//        {
//            try
//            {
//                var restante = GetRemainingSeconds();
//                bool activo = _httpContext.HttpContext.Session.GetString("SesionActiva") != null;
//                if (activo == false)
//                {
//                    _cleaner.LimpiarSesionActual();

//                    return new AppResponse<object>
//                    {
//                        Success = false,
//                        Message = "Sesión expirada",
//                        ErrorMessage = "TIMEOUT",
//                        Data = null
//                    };
//                }
//                // 👇 Aquí RENOVAMOS el último acceso porque la sesión sigue viva
//                //ActualizarUltimoAcceso();
//                return new AppResponse<object>
//                {
//                    Success = true,
//                    Message = "OK",
//                    Data = new { restante }
//                };
//            }
//            catch (Exception ex)
//            {
//                return new AppResponse<object>
//                {
//                    Success = false,
//                    Message = "Error interno",
//                    ErrorMessage = ex.Message
//                };
//            }
//        }
//        public int GetRemainingSeconds()
//        {
//            var ctx = _httpContext.HttpContext;

//            if (!ctx.Session.Keys.Contains("Sesion_UltimoAcceso"))
//                return 0;

//            var raw = ctx.Session.GetString("Sesion_UltimoAcceso");

//            if (!DateTime.TryParse(raw, null, System.Globalization.DateTimeStyles.RoundtripKind, out var ultimo))
//                return 0;

//            var timeout = TimeSpan.FromMinutes(_config.IdleTimeoutMinutes);
//            var expires = ultimo.Add(timeout);
//            var restante = expires - DateTime.UtcNow;

//            return restante.TotalSeconds <= 0 ? 0 : (int)restante.TotalSeconds;
//        }

//        //public async Task<AppResponse<object>> IsSessionTimedOut()
//        //{
//        //    try
//        //    {
//        //        if (!IsSessionActive())
//        //        {
//        //            return new AppResponse<object>
//        //            {
//        //                Success = false,
//        //                Message = "Sesión caducó. No hay HttpContext.",
//        //                ErrorMessage = "Sesión caducó. No hay HttpContext.",
//        //                Data = null
//        //            };
//        //        }

//        //        var ctx = _httpContext.HttpContext;

//        //        // Validar variable crítica de la sesión
//        //        var modulo = _sesionActual.TIPOMODULO;

//        //        if (string.IsNullOrEmpty(modulo))
//        //        {
//        //            return new AppResponse<object>
//        //            {
//        //                Success = false,
//        //                Message = "Sesión caducó: valores esenciales no disponibles.",
//        //                ErrorMessage = "Sesión caducó: USER_DBMS_MODULO vacío.",
//        //                Data = null
//        //            };
//        //        }

//        //        return new AppResponse<object>
//        //        {
//        //            Success = true,
//        //            Message = "YES",
//        //            ErrorMessage = "YES",
//        //            Data = null
//        //        };
//        //    }
//        //    catch (Exception ex)
//        //    {
//        //        return new AppResponse<object>
//        //        {
//        //            Success = false,
//        //            Message = "Sesión caducó (error interno).",
//        //            ErrorMessage = ex.Message,
//        //            Data = null
//        //        };
//        //    }
//        //}

//        // -------------------------------------------------------------
//        // ✅ Cerrar Sesión
//        // -------------------------------------------------------------
//        // -------------------------------------------------------------
//        // 🟩 Cerrar Sesión
//        // -------------------------------------------------------------
//        public async Task<AppResponse<object>> CerrarSesion()
//        {
//            try
//            {
//                _cleaner.LimpiarSesionActual();

//                var ctx = _httpContext.HttpContext;
//                ctx.Session.Clear();

//                ctx.Response.Cookies.Delete(".AspNetCore.Session");
//                ctx.Response.Cookies.Delete(".AspNetCore.Cookies");

//                return new AppResponse<object>
//                {
//                    Success = true,
//                    Message = "Sesión cerrada",
//                    ErrorMessage = "",
//                    Data = null
//                };
//            }
//            catch (Exception ex)
//            {
//                return new AppResponse<object>
//                {
//                    Success = false,
//                    Message = "Error al cerrar sesión",
//                    ErrorMessage = ex.Message
//                };
//            }
//        }

//        //public async Task<AppResponse<object>> CerrarSesion()
//        //{
//        //    try
//        //    {
//        //        if (!IsSessionActive())
//        //        {
//        //            return new AppResponse<object>
//        //            {
//        //                Success = false,
//        //                Message = "No hay HttpContext disponible.",
//        //                ErrorMessage = "HttpContext null",
//        //                Data = null
//        //            };
//        //        }

//        //        var ctx = _httpContext.HttpContext;

//        //        // Limpiar sesión
//        //        ctx.Session.Clear();

//        //        // Eliminar cookies importantes
//        //        ctx.Response.Cookies.Delete(".AspNetCore.Session");
//        //        ctx.Response.Cookies.Delete(".AspNetCore.Cookies");

//        //        return new AppResponse<object>
//        //        {
//        //            Success = true,
//        //            Message = "Sesión cerrada correctamente.",
//        //            ErrorMessage = "",
//        //            Data = null
//        //        };
//        //    }
//        //    catch (Exception ex)
//        //    {
//        //        return new AppResponse<object>
//        //        {
//        //            Success = false,
//        //            Message = "Error al cerrar sesión.",
//        //            ErrorMessage = ex.Message,
//        //            Data = null
//        //        };
//        //    }
//        //}
//    }
//}

