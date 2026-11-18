using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.Email.Queue;

public sealed class QueueHealthCheck(IMessageBus bus, IOptions<EmailQueueOptions> options) : IHealthCheck
{
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (bus is null || options.Value is null || !options.Value.IsValid())
            return Task.FromResult(HealthCheckResult.Unhealthy("Configuración de cola inválida."));
        return Task.FromResult(HealthCheckResult.Healthy("Configuracion de cola valida; conectividad del broker no verificada."));
    }
}
