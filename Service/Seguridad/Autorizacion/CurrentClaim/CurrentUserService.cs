using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Text;

namespace MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim
{
    public interface ICurrentUserService
    {
        string? UserId { get; }
        List<string> Permisos { get; }
        string? uid { get; }
        public int UserIdInt { get; }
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
        public string? uid => _httpContextAccessor.HttpContext?.User?
               .FindFirst("uid")?.Value;
        public int UserIdInt =>
        int.TryParse(uid, out var id) ? id : 0;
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
            return Permisos.Contains(permission);
        }
        public string ? GetClaimValue(string claimType)
        {
            return _httpContextAccessor.HttpContext?.User?
                .FindFirst(claimType)?.Value;
        }
    }

}
