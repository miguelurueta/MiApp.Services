namespace MiApp.Services.Service.Email.Queue;

public interface IConsumidorMensajes
{
    Task ConsumirAsync(CancellationToken ct);
}
