using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using MiApp.Repository.Repositorio.Email;

namespace MiApp.Services.Service.Email.Queue;

public sealed class EmailWorkerStatus
{
    private int running;
    public bool IsRunning => Volatile.Read(ref running) == 1;
    public void SetRunning(bool value) => Interlocked.Exchange(ref running, value ? 1 : 0);
}

/// <summary>Passive runtime status plus one bounded repository read; never sends or consumes mail.</summary>
public sealed class EmailWorkerHealthCheck(IRepositorioCorreo repository, IOptions<EmailQueueOptions> options,
    IOptions<EmailDispatchOptions> dispatch, EmailWorkerStatus status) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken ct = default)
    {
        if (!options.Value.IsValid()) return HealthCheckResult.Unhealthy("EMAIL_WORKER_OPTIONS_INVALID");
        if (!options.Value.UseAzureServiceBus)
            return HealthCheckResult.Healthy("EMAIL_WORKER_DISABLED; remote connectivity not checked.");
        if (!status.IsRunning) return HealthCheckResult.Unhealthy("EMAIL_WORKER_NOT_RUNNING");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            var response = await repository.ObtenerProveedorAsync("AZURE_ACS", dispatch.Value.DefaultDbAlias, timeout.Token).WaitAsync(timeout.Token);
            return response.success ? HealthCheckResult.Healthy("EMAIL_WORKER_RUNNING; repository readable; broker/provider connectivity not checked.")
                : HealthCheckResult.Unhealthy("EMAIL_REPOSITORY_UNAVAILABLE");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return HealthCheckResult.Unhealthy("EMAIL_REPOSITORY_UNAVAILABLE"); }
    }
}
