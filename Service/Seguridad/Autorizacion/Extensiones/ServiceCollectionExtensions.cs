using MiApp.Services.Service.Seguridad.Autorizacion.Constructoras;
using Microsoft.Extensions.DependencyInjection;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Extensiones
{
    public static class ServiceCollectionExtensions
    {
        public static IServiceCollection AddDocuArchiSecurity(this IServiceCollection services)
        {
            services.AddScoped<GestionDocumentalClaimsBuilder>();
            services.AddScoped<WorkflowClaimsBuilder>();
            services.AddScoped<WorkflowDiagramadorClaimsBuilder>();
            services.AddScoped<RadicacionClaimsBuilder>();
            services.AddScoped<IAdministracionClaimsProvider, AdministracionClaimsProvider>();
            services.AddScoped<PermissionClaimsOrchestrator>();
            services.AddAuthorizationCore(o => o.AddDocuArchiPolicies());
            return services;
        }
    }

}
