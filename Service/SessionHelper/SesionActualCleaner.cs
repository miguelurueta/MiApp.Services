using DocuArchiCore.Abstractions.Security;
using Microsoft.AspNetCore.Http;
using System.Reflection;

namespace MiApp.Services.Service.SessionHelper
{
    public interface ISesionActualCleaner
    {
        void LimpiarSesionActual();
    }

    public class SesionActualCleaner : ISesionActualCleaner
    {
        private readonly ISesionActual _sesion;
        private readonly IHttpContextAccessor _http;

        public SesionActualCleaner(ISesionActual sesion, IHttpContextAccessor http)
        {
            _sesion = sesion;
            _http = http;
        }

        public void LimpiarSesionActual()
        {
            // -----------------------------------------------------
            // 1️⃣ Limpiar TODAS las propiedades públicas SETTABLE
            // -----------------------------------------------------
            var props = _sesion
                .GetType()
                .GetProperties(BindingFlags.Public | BindingFlags.Instance);

            foreach (var p in props)
            {
                if (!p.CanWrite) continue; // evitar propiedades de solo lectura

                var type = p.PropertyType;

                // Strings → null
                if (type == typeof(string))
                {
                    p.SetValue(_sesion, null);
                    continue;
                }

                // Int o Int? → 0
                if (type == typeof(int) || type == typeof(int?))
                {
                    p.SetValue(_sesion, 0);
                    continue;
                }

                // Bool o Bool? → false
                if (type == typeof(bool) || type == typeof(bool?))
                {
                    p.SetValue(_sesion, false);
                    continue;
                }

                // DateTime? → null
                if (type == typeof(DateTime?) || type == typeof(DateTime))
                {
                    p.SetValue(_sesion, null);
                    continue;
                }

                // Otros tipos complejos → null (Perfiles, listas, objetos)
                p.SetValue(_sesion, null);
            }

            // -----------------------------------------------------
            // 2️⃣ Limpiar la sesión del usuario
            // -----------------------------------------------------
            _http.HttpContext?.Session?.Clear();

            // Opcional: eliminar cookie de sesión si deseas forzar nueva sesión
            // _http.HttpContext?.Response?.Cookies.Delete(".AspNetCore.Session");
        }
    }
}

