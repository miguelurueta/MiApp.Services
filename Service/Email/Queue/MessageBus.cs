using System.Collections.Concurrent;

namespace MiApp.Services.Service.Email.Queue;

/// <summary>Broker local provisional: conserva mensajes en memoria para el contrato EMAIL-05.</summary>
public sealed class MessageBus : IMessageBus
{
    private readonly ConcurrentDictionary<string, object> _messages = new(StringComparer.Ordinal);

    public Task PublishAsync<T>(T message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (message is null) throw new ArgumentNullException(nameof(message));
        var id = message.GetType().GetProperty("MessageId")?.GetValue(message) as string;
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("MessageId es obligatorio.", nameof(message));
        if (!_messages.TryAdd(id, message)) throw new InvalidOperationException("MessageId duplicado.");
        return Task.CompletedTask;
    }

    public Task AckAsync(string messageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        _messages.TryRemove(messageId, out _);
        return Task.CompletedTask;
    }

    public Task NackAsync(string messageId, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }
}
