using System.Text.Json;
using Azure;
using Azure.Identity;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.Email.Queue;

namespace MiApp.Services.Service.Email.Queue;

public sealed class AzureServiceBusMessageBus : IMessageBus, IAsyncDisposable
{
    private readonly ServiceBusClient _client;
    private readonly ServiceBusSender _sender;
    private readonly EmailQueueOptions _options;
    private readonly ILogger<AzureServiceBusMessageBus> _logger;

    public AzureServiceBusMessageBus(IOptions<EmailQueueOptions> options, ILogger<AzureServiceBusMessageBus> logger)
    {
        _options = options.Value;
        _logger = logger;
        if (!_options.UseAzureServiceBus || !_options.IsValid())
            throw new InvalidOperationException("La configuración de Azure Service Bus no es válida.");
        _client = CreateClient(_options);
        _sender = _client.CreateSender(_options.QueueName);
    }

    public async Task PublishAsync<T>(T message, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(message);
        var json = JsonSerializer.Serialize(message);
        var envelope = message as EmailQueueMessageV1 ?? throw new ArgumentException("El mensaje debe ser EmailQueueMessageV1.", nameof(message));
        if (string.IsNullOrWhiteSpace(envelope.MessageId) || string.IsNullOrWhiteSpace(envelope.CorrelationId))
            throw new ArgumentException("MessageId y CorrelationId son obligatorios.", nameof(message));
        var busMessage = new ServiceBusMessage(json)
        {
            MessageId = envelope.MessageId,
            CorrelationId = envelope.CorrelationId,
            Subject = "email-dispatch"
        };
        busMessage.ApplicationProperties["providerCode"] = envelope.ProveedorEnvio;
        busMessage.ApplicationProperties["idEmailOutbox"] = envelope.IdEmailOutbox;
        await _sender.SendMessageAsync(busMessage, ct);
        _logger.LogInformation("Email queue message published. MessageId {MessageId}, CorrelationId {CorrelationId}", envelope.MessageId, envelope.CorrelationId);
    }

    public Task AckAsync(string messageId, CancellationToken ct) => throw new NotSupportedException("El ACK lo realiza el consumidor con el lock del mensaje.");
    public Task NackAsync(string messageId, CancellationToken ct) => throw new NotSupportedException("El NACK lo realiza el consumidor con el lock del mensaje.");
    public async ValueTask DisposeAsync() { await _sender.DisposeAsync(); await _client.DisposeAsync(); }

    private static ServiceBusClient CreateClient(EmailQueueOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.ConnectionString)) return new ServiceBusClient(options.ConnectionString);
        throw new InvalidOperationException("Configure Azure Service Bus connection string through secret manager or environment.");
    }
}