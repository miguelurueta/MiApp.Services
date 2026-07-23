using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim
{
    public interface ICurrentUserService
    {
        string? UserId { get; }
        List<string> Permisos { get; }
        string? uid { get; }
        public int UserIdInt { get; }
        string? Login { get; }
        int UsuarioIdInt { get; }
        string? Alias { get; }
        string? Nombre { get; }
        string ResolveLoginOrThrow();
        int ResolveUsuarioIdOrThrow();
        string ResolveAliasOrThrow();
        bool HasPermission(string v);
        public string? GetClaimValue(string claimType);
    }

    public class CurrentUserService : ICurrentUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public CurrentUserService(IHttpContextAccessor accessor)
        {
            _httpContextAccessor = accessor;
        }

        public string? Login => NormalizeLogin(GetClaimValue("login") ?? ResolveLegacyLogin());

        public string? Alias => NormalizeText(GetClaimValue("defaulalias"));

        public string? Nombre => NormalizeText(GetClaimValue("name"));

        public string? uid => _httpContextAccessor.HttpContext?.User?
               .FindFirst("uid")?.Value;

        public int UserIdInt => UsuarioIdInt;

        public int UsuarioIdInt => ResolveUsuarioIdOrDefault();

        public string? UserId =>
            _httpContextAccessor.HttpContext?.User?
                .FindFirst(ClaimTypes.NameIdentifier)?.Value;

        public List<string> Permisos =>
            _httpContextAccessor.HttpContext?.User?
                .FindAll(DocuArchiClaimTypes.permisos)
                .Select(c => c.Value)
                .ToList() ?? new List<string>();

        public bool HasPermission(string permission)
        {
            return !string.IsNullOrWhiteSpace(permission) &&
                Permisos.Any(x => string.Equals(x?.Trim(), permission.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        public string ResolveLoginOrThrow()
        {
            var login = Login;
            if (string.IsNullOrWhiteSpace(login))
            {
                throw new SecurityException("Claim invalido: login");
            }

            return login;
        }

        public int ResolveUsuarioIdOrThrow()
        {
            var raw = GetFirstClaimValue("usuarioid", "uid", ClaimTypes.NameIdentifier);
            if (!int.TryParse(raw, out var usuarioId) || usuarioId <= 0)
            {
                throw new SecurityException("Claim invalido: usuarioid");
            }

            return usuarioId;
        }

        public string ResolveAliasOrThrow()
        {
            var alias = Alias;
            if (string.IsNullOrWhiteSpace(alias))
            {
                throw new SecurityException("Claim invalido: defaulalias");
            }

            return alias;
        }

        public string? GetClaimValue(string claimType)
        {
            return _httpContextAccessor.HttpContext?.User?
                .FindFirst(claimType)?.Value;
        }

        private int ResolveUsuarioIdOrDefault()
        {
            return int.TryParse(GetFirstClaimValue("usuarioid", "uid", ClaimTypes.NameIdentifier), out var id) && id > 0
                ? id
                : 0;
        }

        private string? GetFirstClaimValue(params string[] claimTypes)
        {
            foreach (var claimType in claimTypes)
            {
                var value = GetClaimValue(claimType);
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            return null;
        }

        private string? ResolveLegacyLogin()
        {
            var principal = _httpContextAccessor.HttpContext?.User;
            return principal?.Identity?.Name
                ?? principal?.Claims?.FirstOrDefault(c => string.Equals(c.Type, "usuario", StringComparison.OrdinalIgnoreCase))?.Value
                ?? principal?.Claims?.FirstOrDefault(c => string.Equals(c.Type, "name", StringComparison.OrdinalIgnoreCase))?.Value
                ?? principal?.Claims?.FirstOrDefault(c => string.Equals(c.Type, "sub", StringComparison.OrdinalIgnoreCase))?.Value;
        }

        private static string? NormalizeLogin(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : value.Trim().ToUpperInvariant();
        }

        private static string? NormalizeText(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? null
                : value.Trim();
        }
    }
}
