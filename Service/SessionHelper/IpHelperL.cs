using Microsoft.AspNetCore.Http;
using System;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.SessionHelper
{
    public interface IIpHelper {
        string ObtenerDireccionIP(HttpContext context);
        string ObtenerUserAgent(HttpContext context);
        string DetectarSistemaOperativo(string userAgent);
        string DetectarNavegador(string userAgent);
        string DetectarDispositivo(string userAgent);
    }
    public  class IpHelperL : IIpHelper
    {
        // ========================================================
        // 🧩 1. OBTENER IP REAL — Cloudflare + Proxy + Fallback
        // ========================================================
        public  string ObtenerDireccionIP(HttpContext context)
        {
            try
            {
                if (context == null || context.Request == null)
                    return "#Sin contexto HTTP disponible";

                // 1️⃣ Cloudflare: CF-Connecting-IP
                string ip = context.Request.Headers["CF-Connecting-IP"].ToString();
                if (EsIpValida(ip))
                    return NormalizarIp(ip);

                // 2️⃣ Estándar: X-Forwarded-For
                ip = context.Request.Headers["X-Forwarded-For"].ToString();

                if (!string.IsNullOrWhiteSpace(ip))
                {
                    // Puede venir "IP1, IP2, IP3"
                    string primeraIp = ip.Split(',').First().Trim();

                    if (EsIpValida(primeraIp))
                        return NormalizarIp(primeraIp);
                }

                // 3️⃣ RemoteIpAddress
                if (context.Connection?.RemoteIpAddress != null)
                {
                    ip = context.Connection.RemoteIpAddress.ToString();
                    return NormalizarIp(ip);
                }

                return "#IP no disponible";
            }
            catch (Exception ex)
            {
                return "#Error obteniendo IP: " + ex.Message;
            }
        }

        // ========================================================
        // 🛡 2. VALIDACIÓN ANTI-SPOOFING
        // ========================================================
        private static bool EsIpValida(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip))
                return false;

            // Evita valores maliciosos o inyección de encabezados
            if (ip.Contains(":") && !IPAddress.TryParse(ip, out _))
                return false;

            // Regex IPv4
            var regexIpv4 = new Regex(@"^(\d{1,3}\.){3}\d{1,3}$");
            if (regexIpv4.IsMatch(ip))
            {
                return ip.Split('.').All(segmento =>
                    int.TryParse(segmento, out int num) && num >= 0 && num <= 255);
            }

            // IPv6 válida
            if (IPAddress.TryParse(ip, out _))
                return true;

            return false;
        }

        // ========================================================
        // 🧮 3. NORMALIZAR IP (ej. eliminar IPv6 mapeada "::ffff:")
        // ========================================================
        private static string NormalizarIp(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip))
                return ip;

            // IPv6 mapeada a IPv4: ::ffff:192.168.0.1
            if (ip.Contains("::ffff:"))
                return ip.Replace("::ffff:", "");

            return ip;
        }

        // ========================================================
        // 🧩 4. OBTENER USER-AGENT
        // ========================================================
        public  string ObtenerUserAgent(HttpContext context)
        {
            try
            {
                return context?.Request?.Headers["User-Agent"].ToString()
                       ?? "#UserAgent no disponible";
            }
            catch
            {
                return "#Error obteniendo UserAgent";
            }
        }

        // ========================================================
        // 🖥 5. DETECTAR SISTEMA OPERATIVO
        // ========================================================
        public  string DetectarSistemaOperativo(string userAgent)
        {
            if (string.IsNullOrWhiteSpace(userAgent))
                return "Desconocido";

            if (userAgent.Contains("Windows NT 10")) return "Windows 10";
            if (userAgent.Contains("Windows NT 6.3")) return "Windows 8.1";
            if (userAgent.Contains("Windows NT 6.2")) return "Windows 8";
            if (userAgent.Contains("Windows NT 6.1")) return "Windows 7";
            if (userAgent.Contains("Mac OS X")) return "macOS";
            if (userAgent.Contains("Android")) return "Android";
            if (userAgent.Contains("iPhone") || userAgent.Contains("iPad")) return "iOS";
            if (userAgent.Contains("Linux")) return "Linux";

            return "Desconocido";
        }

        // ========================================================
        // 🌐 6. DETECTAR NAVEGADOR
        // ========================================================
        public  string DetectarNavegador(string userAgent)
        {
            if (string.IsNullOrWhiteSpace(userAgent))
                return "Desconocido";

            if (userAgent.Contains("Edg")) return "Microsoft Edge";
            if (userAgent.Contains("Chrome")) return "Google Chrome";
            if (userAgent.Contains("Firefox")) return "Mozilla Firefox";
            if (userAgent.Contains("Safari") && !userAgent.Contains("Chrome")) return "Apple Safari";
            if (userAgent.Contains("Opera") || userAgent.Contains("OPR")) return "Opera";

            return "Desconocido";
        }

        // ========================================================
        // 📱 7. DETECTAR TIPO DE DISPOSITIVO (Móvil, Tablet, Desktop)
        // ========================================================
        public  string DetectarDispositivo(string userAgent)
        {
            if (string.IsNullOrWhiteSpace(userAgent))
                return "Desconocido";

            if (Regex.IsMatch(userAgent, "iPhone|Android.*Mobile|Windows Phone"))
                return "Móvil";

            if (Regex.IsMatch(userAgent, "iPad|Android"))
                return "Tablet";

            return "Desktop";
        }

    }
}
