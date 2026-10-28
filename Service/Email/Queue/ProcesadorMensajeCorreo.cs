using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.Email.Queue;
using MiApp.Repository.Repositorio.Email;

namespace MiApp.Services.Service.Email.Queue;

public sealed record ResultadoMensajeCorreo(bool Confirmar, bool EnviarDlq, string Codigo);

public interface IProcesadorMensajeCorreo
{
    Task<ResultadoMensajeCorreo> ProcesarAsync(EmailQueueMessageV1 mensaje, int entrega, string alias, CancellationToken ct);
}

/// <summary>Procesa el contenido persistido; el consumidor conserva el lock y realiza el settlement del broker.</summary>
public sealed class ProcesadorMensajeCorreo(IRepositorioCorreo repository, IEmailProviderResolver providers,
    IOptions<EmailQueueOptions> options) : IProcesadorMensajeCorreo
{
    public async Task<ResultadoMensajeCorreo> ProcesarAsync(EmailQueueMessageV1 mensaje, int entrega, string alias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (mensaje.IdEmailOutbox <= 0 || mensaje.IdEmailOutbox > int.MaxValue
            || string.IsNullOrWhiteSpace(mensaje.MessageId) || string.IsNullOrWhiteSpace(mensaje.CorrelationId))
            return new(false, true, "invalid_payload");
        var response = await repository.ObtenerOutboxPorIdAsync((int)mensaje.IdEmailOutbox, alias, ct);
        if (!response.success || response.data is null) return new(false, false, "outbox_not_found");
        var outbox = response.data;
        if (outbox.MessageId != mensaje.MessageId || outbox.CorrelationId != mensaje.CorrelationId
            || outbox.ProveedorEnvio != mensaje.ProveedorEnvio)
            return new(false, true, "outbox_envelope_mismatch");
        if (outbox.EstadoEnvio == "ENVIADO") return new(true, false, "already_sent");
        if (outbox.EstadoEnvio is "ENVIO_INCIERTO" or "FALLIDO") return new(false, true, "manual_review_required");
        if (outbox.EstadoEnvio == "ENVIANDO") return new(false, false, "outbox_in_flight");
        if (outbox.EstadoEnvio is not ("EN_COLA" or "PUBLICADO" or "REINTENTO" or "PUBLICANDO"))
            return new(false, true, "outbox_state_not_sendable");
        var previousState = outbox.EstadoEnvio;
        var previousAttempt = outbox.Intento;
        outbox.EstadoEnvio = "ENVIANDO";
        outbox.Intento = checked(previousAttempt + 1);
        outbox.LastAttemptAt = DateTime.UtcNow;
        var claimed = await repository.ActualizarEstadoOutboxCondicionalAsync(outbox, previousState, previousAttempt, alias, ct);
        if (!claimed.success || !claimed.data) return new(false, false, "outbox_claim_lost");

        EmailProviderResult result;
        try { result = await providers.Resolve(outbox.ProveedorEnvio).SendAsync(outbox, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            outbox.EstadoEnvio = "ENVIO_INCIERTO";
            outbox.ErrorCode = "EMAIL_PROVIDER_OUTCOME_UNKNOWN";
            outbox.ErrorMessage = "No fue posible confirmar el resultado del proveedor.";
            var uncertain = await repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct);
            return new(false, uncertain.success && uncertain.data, "provider_outcome_unknown");
        }

        if (result.Success)
        {
            outbox.EstadoEnvio = "ENVIADO"; outbox.ProviderMessageId = result.ProviderMessageId;
            outbox.SentAt = DateTime.UtcNow; outbox.ErrorCode = null; outbox.ErrorMessage = null;
            var saved = await repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct);
            if (saved.success && saved.data) return new(true, false, "sent_state_persisted");
            // A provider may have accepted the email. Never automatically send it again if this state can be recorded.
            outbox.EstadoEnvio = "ENVIO_INCIERTO";
            outbox.ErrorCode = "EMAIL_SENT_STATE_NOT_CONFIRMED";
            outbox.ErrorMessage = "El proveedor acepto la solicitud; su estado requiere conciliacion.";
            await repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct);
            return new(false, false, "sent_state_not_persisted");
        }
        var exhausted = entrega >= options.Value.MaxRetries.GetValueOrDefault(1);
        outbox.EstadoEnvio = exhausted ? "FALLIDO" : "REINTENTO";
        outbox.ErrorCode = "EMAIL_PROVIDER_REJECTED";
        outbox.ErrorMessage = "El proveedor no acepto la solicitud de envio.";
        outbox.LastAttemptAt = DateTime.UtcNow;
        if (exhausted) outbox.FailedAt = DateTime.UtcNow;
        var failed = await repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct);
        return new(false, exhausted && failed.success && failed.data, "provider_rejected");
    }
}
