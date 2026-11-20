using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MiApp.Services.Service.Email.Queue;

namespace MiApp.Services.Service.Email.Providers.Azure;

/// <summary>Expone configuracion local de ACS sin enviar correo ni afirmar conectividad remota.</summary>
/// <param name="options">Credenciales y limites locales del adaptador; sus valores no se exponen.</param>
/// <param name="broker">Permite distinguir el motor deshabilitado de un fallo de configuracion activo.</param>
public sealed class AzureCommunicationHealthCheck(IOptions<EmailAcsOptions> options,
    IOptions<EmailQueueOptions> broker) : IHealthCheck
{
    /// <summary>Conserva el nombre IHealthCheck y comprueba presencia de opciones sin operaciones de red.</summary>
    /// <param name="context">Contexto del framework de health checks.</param>
    /// <param name="ct">Cancelacion solicitada por el llamador.</param>
    /// <returns>Healthy deshabilitado, Unhealthy configuracion invalida, o Degraded porque ACS remoto no se comprobo.</returns>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (!broker.Value.UseAzureServiceBus)
            return Task.FromResult(HealthCheckResult.Healthy("EMAIL_ACS_DISABLED; remote connectivity not checked."));
        if (!options.Value.IsValid() || !options.Value.ValidarLimitesLocales())
            return Task.FromResult(HealthCheckResult.Unhealthy("EMAIL_ACS_LOCAL_OPTIONS_INVALID"));
        return Task.FromResult(HealthCheckResult.Degraded("EMAIL_ACS_LOCAL_OPTIONS_PRESENT; sender checked per Outbox; remote connectivity not checked."));
    }
}
