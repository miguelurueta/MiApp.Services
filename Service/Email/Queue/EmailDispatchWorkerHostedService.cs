using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MiApp.Services.Service.Email.Queue;

namespace MiApp.Services.Service.Email.Queue;

/// <summary>Ejecuta el consumidor durable del Email Dispatch Engine cuando Azure Service Bus está habilitado.</summary>
public sealed class EmailDispatchWorkerHostedService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<EmailDispatchWorkerHostedService> _logger;
    public EmailDispatchWorkerHostedService(IServiceScopeFactory scopeFactory, ILogger<EmailDispatchWorkerHostedService> logger)
    { _scopeFactory = scopeFactory; _logger = logger; }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var consumer = scope.ServiceProvider.GetRequiredService<IConsumidorMensajes>();
                await consumer.ConsumirAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Email Dispatch Worker detenido temporalmente; se reintentará iniciar el consumidor.");
                await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
    }
}