namespace MiApp.Services.Service.Email.Queue;

public interface IMessageBus
{
    Task PublishAsync<T>(T message, CancellationToken ct);
    Task AckAsync(string messageId, CancellationToken ct);
    Task NackAsync(string messageId, CancellationToken ct);
}
