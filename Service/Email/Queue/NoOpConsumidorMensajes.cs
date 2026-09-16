using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Email.Queue;

public sealed class NoOpConsumidorMensajes(ILogger<NoOpConsumidorMensajes> logger) : ConsumidorMensajesBase(logger)
{
    public override Task ConsumirAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
