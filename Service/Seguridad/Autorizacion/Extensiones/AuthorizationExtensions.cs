
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using Microsoft.AspNetCore.Authorization;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Extensiones
{
    public static class AuthorizationExtensions
    {
        public static void AddDocuArchiPolicies(this AuthorizationOptions options)
        {
            foreach (var perm in PermissionCatalogRegistry.GetAllPermissions())
            {
                options.AddPolicy(perm, policy =>
                    policy.RequireClaim(DocuArchiClaimTypes.permisos, perm));
            }
        }
    }
}
