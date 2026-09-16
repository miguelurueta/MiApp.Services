using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Email.Queue;

public abstract class ConsumidorMensajesBase(ILogger logger) : IConsumidorMensajes
{
    protected readonly ILogger Logger = logger ?? throw new ArgumentNullException(nameof(logger));
    public abstract Task ConsumirAsync(CancellationToken ct);
}
