using System.Diagnostics;
using MiApp.DTOs.DTOs.Email.Queue;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Email.Queue;

public sealed class ServicioColaCorreo(IMessageBus messageBus, ILogger<ServicioColaCorreo> logger) : IServicioColaCorreo
{
    private static readonly ActivitySource ActivitySource = new("MiApp.Email.Queue");

    public async Task PublicarAsync(EmailQueueMessageV1 mensaje, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        if (string.IsNullOrWhiteSpace(mensaje.MessageId) || string.IsNullOrWhiteSpace(mensaje.CorrelationId))
            throw new ArgumentException("MessageId y CorrelationId son obligatorios.", nameof(mensaje));
        using var activity = ActivitySource.StartActivity("EmailQueue.Publish");
        activity?.SetTag("email.message_id", mensaje.MessageId);
        activity?.SetTag("email.correlation_id", mensaje.CorrelationId);
        activity?.SetTag("queue.name", "correo.enviar.v1");
        await messageBus.PublishAsync(mensaje, ct).ConfigureAwait(false);
        logger.LogInformation("Email queue published MessageId={MessageId} CorrelationId={CorrelationId} CodigoProceso={CodigoProceso}", mensaje.MessageId, mensaje.CorrelationId, mensaje.CodigoProceso);
    }
}
