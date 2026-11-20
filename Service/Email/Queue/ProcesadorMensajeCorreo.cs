using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Email;
using MiApp.DTOs.DTOs.Email.Queue;
using MiApp.Repository.Repositorio.Email;
using MiApp.Services.Service.Email.Attachments;

namespace MiApp.Services.Service.Email.Queue;

public sealed record ResultadoMensajeCorreo(bool Confirmar, bool EnviarDlq, string Codigo);

public interface IProcesadorMensajeCorreo
{
    Task<ResultadoMensajeCorreo> ProcesarAsync(EmailQueueMessageV1 mensaje, int entrega, string alias, CancellationToken ct);
}

/// <summary>Procesa el contenido persistido; el consumidor conserva el lock y realiza el settlement del broker.</summary>
public sealed class ProcesadorMensajeCorreo(IRepositorioCorreo repository, IEmailProviderResolver providers,
    IOptions<EmailQueueOptions> options, IEmailAttachmentStore? attachmentStore,
    IOptions<EmailAttachmentOptions>? attachmentOptions) : IProcesadorMensajeCorreo
{
    public ProcesadorMensajeCorreo(IRepositorioCorreo repository, IEmailProviderResolver providers,
        IOptions<EmailQueueOptions> options) : this(repository, providers, options, null, null) { }
    private readonly ILogger<ProcesadorMensajeCorreo> diagnosticsLogger = NullLogger<ProcesadorMensajeCorreo>.Instance;

    public ProcesadorMensajeCorreo(IRepositorioCorreo repository, IEmailProviderResolver providers,
        IOptions<EmailQueueOptions> options, IEmailAttachmentStore? attachmentStore,
        IOptions<EmailAttachmentOptions>? attachmentOptions, ILogger<ProcesadorMensajeCorreo> logger)
        : this(repository, providers, options, attachmentStore, attachmentOptions)
    {
        ArgumentNullException.ThrowIfNull(logger);
        diagnosticsLogger = logger;
    }

    private EmailProviderFailureDiagnostic RecordProviderFailure(Exception error, int outboxId)
    {
        var diagnostic = EmailProviderFailureDiagnostic.FromException(error);
        try
        {
            diagnosticsLogger.LogError(new EventId(24601, "EmailProviderFailure"),
                "Email worker stage={Stage} errorCode=EMAIL_PROVIDER_OUTCOME_UNKNOWN OutboxId={OutboxId} ExceptionType={ExceptionType} CauseType={CauseType} HttpStatus={HttpStatus} SocketCode={SocketCode} TransportCode={TransportCode} RequestId={RequestId}",
                diagnostic.Stage, outboxId, diagnostic.ExceptionType, diagnostic.CauseType,
                diagnostic.HttpStatus, diagnostic.SocketCode, diagnostic.TransportCode, diagnostic.RequestId);
        }
        catch (Exception) { /* Logging failure must not prevent durable quarantine. */ }
        return diagnostic;
    }
    public async Task<ResultadoMensajeCorreo> ProcesarAsync(EmailQueueMessageV1 mensaje, int entrega, string alias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (mensaje.IdEmailOutbox <= 0 || mensaje.IdEmailOutbox > int.MaxValue
            || string.IsNullOrWhiteSpace(mensaje.MessageId) || string.IsNullOrWhiteSpace(mensaje.CorrelationId)
            || mensaje.MessageId.Length > 80 || mensaje.CorrelationId.Length > 120
            || mensaje.MessageId.Any(char.IsControl) || mensaje.CorrelationId.Any(char.IsControl))
            return new(false, true, "invalid_payload");
        AppResponses<RaEmailOutbox?> response;
        try { response = await EmailWorkerTelemetry.MeasureAsync("read", () => repository.ObtenerOutboxPorIdAsync((int)mensaje.IdEmailOutbox, alias, ct)); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception) { return new(false, entrega >= options.Value.EffectiveMaxDeliveries, "outbox_read_failed"); }
        if (!response.success) return new(false, entrega >= options.Value.EffectiveMaxDeliveries, "outbox_read_failed");
        if (response.data is null) return new(false, entrega >= options.Value.EffectiveMaxDeliveries, "outbox_not_found");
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
        // Intento is the durable CAS/recovery version, not a count of provider calls.
        if (previousAttempt < 0 || previousAttempt >= options.Value.EffectiveMaxProcessingAttempts
            || entrega > options.Value.EffectiveMaxDeliveries)
        {
            outbox.EstadoEnvio = "FALLIDO";
            outbox.ErrorCode = "EMAIL_RETRY_BUDGET_EXHAUSTED";
            outbox.ErrorMessage = "Se agoto el presupuesto de procesamiento; requiere revision.";
            outbox.FailedAt = DateTime.UtcNow;
            var terminal = await EmailWorkerTelemetry.MeasureAsync("acquire", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, previousState, previousAttempt, alias, ct));
            return new(false, terminal.success && terminal.data, "retry_budget_exhausted");
        }
        outbox.EstadoEnvio = "ENVIANDO";
        outbox.Intento = checked(previousAttempt + 1);
        outbox.LastAttemptAt = DateTime.UtcNow;
        var claimed = await EmailWorkerTelemetry.MeasureAsync("acquire", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, previousState, previousAttempt, alias, ct));
        if (!claimed.success || !claimed.data) return new(false, false, "outbox_claim_lost");

        EmailProviderResult? preparationFailure = null;
        IEmailProvider? provider = null;
        IReadOnlyList<EmailAttachmentContent> contents = [];
        if (preparationFailure is null && (outbox.CantidadAdjuntos != 0 || outbox.HashManifiestoAdjuntos is not null))
        {
            try
            {
                if (outbox.CantidadAdjuntos is < 1 or > 100 || outbox.HashManifiestoAdjuntos is null)
                    throw new EmailAttachmentException("EMAIL_ATTACHMENT_MANIFEST_INVALID", true);
                if (attachmentStore is null || attachmentOptions?.Value.Enabled != true)
                    throw new EmailAttachmentException("EMAIL_ATTACHMENTS_DISABLED", true);
                var files = await repository.ObtenerAdjuntosAsync(outbox.IdEmailOutbox, alias, ct);
                if (!files.success || files.data is null)
                    throw new EmailAttachmentException("EMAIL_ATTACHMENT_READ_UNAVAILABLE", false);
                if (files.data.Count != outbox.CantidadAdjuntos
                    || files.data.Any(f => f.IdEmailOutbox != outbox.IdEmailOutbox)
                    || EmailAttachmentManifest.Hash(files.data) != outbox.HashManifiestoAdjuntos)
                    throw new EmailAttachmentException("EMAIL_ATTACHMENT_MANIFEST_INVALID", true);
                EmailAttachmentManifest.Validate(files.data, attachmentOptions.Value, outbox);
                var loaded = new List<EmailAttachmentContent>();
                foreach (var file in files.data.OrderBy(f => f.Orden))
                    loaded.Add(await EmailWorkerTelemetry.MeasureAsync("attachments", () => attachmentStore.ReadVerifiedAsync(file, ct)));
                contents = loaded;
            }
            catch (OperationCanceledException) { throw; }
            catch (EmailAttachmentException ex)
            {
                preparationFailure = new(false, ErrorCode: ex.Code) { PermanentFailure = ex.Permanent };
            }
            catch (Exception)
            {
                // No provider has been called: storage failure is safe to retry and must not become an uncertain send.
                preparationFailure = new(false, ErrorCode: "EMAIL_ATTACHMENT_READ_UNAVAILABLE");
            }
        }
        if (preparationFailure is null)
        {
            try
            {
                provider = providers.Resolve(outbox.ProveedorEnvio);
                if (contents.Count > 0 && provider is not IEmailAttachmentProvider)
                    preparationFailure = new(false, ErrorCode: "EMAIL_ATTACHMENT_PROVIDER_UNAVAILABLE") { PermanentFailure = true };
            }
            catch (Exception) { preparationFailure = new(false, ErrorCode: "EMAIL_PROVIDER_UNAVAILABLE") { PermanentFailure = true }; }
        }
        EmailProviderResult result;
        try
        {
            result = preparationFailure ?? (contents.Count == 0
                ? await EmailWorkerTelemetry.MeasureAsync("provider", () => provider!.SendAsync(outbox, ct))
                : await EmailWorkerTelemetry.MeasureAsync("provider", () => ((IEmailAttachmentProvider)provider!).SendWithAttachmentsAsync(outbox, contents, ct)));
        }
        catch (OperationCanceledException error) when (ct.IsCancellationRequested)
        {
            RecordProviderFailure(error, outbox.IdEmailOutbox);
            throw;
        }
        catch (Exception error)
        {
            var diagnostic = RecordProviderFailure(error, outbox.IdEmailOutbox);
            outbox.EstadoEnvio = "ENVIO_INCIERTO";
            outbox.ErrorCode = "EMAIL_PROVIDER_OUTCOME_UNKNOWN";
            outbox.ErrorMessage = "No fue posible confirmar el resultado del proveedor. Diagnostic=" + JsonSerializer.Serialize(diagnostic);
            var uncertain = await EmailWorkerTelemetry.MeasureAsync("persist", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct));
            return new(false, uncertain.success && uncertain.data, "provider_outcome_unknown");
        }

        if (result.Success)
        {
            outbox.EstadoEnvio = "ENVIADO"; outbox.ProviderMessageId = result.ProviderMessageId;
            outbox.SentAt = DateTime.UtcNow; outbox.ErrorCode = null; outbox.ErrorMessage = null;
            var saved = await EmailWorkerTelemetry.MeasureAsync("persist", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct));
            if (saved.success && saved.data) return new(true, false, "sent_state_persisted");
            // A provider may have accepted the email. Never automatically send it again if this state can be recorded.
            outbox.EstadoEnvio = "ENVIO_INCIERTO";
            outbox.ErrorCode = "EMAIL_SENT_STATE_NOT_CONFIRMED";
            outbox.ErrorMessage = "El proveedor acepto la solicitud; su estado requiere conciliacion.";
            await EmailWorkerTelemetry.MeasureAsync("persist", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct));
            return new(false, false, "sent_state_not_persisted");
        }
        var exhausted = result.PermanentFailure || entrega >= options.Value.EffectiveMaxDeliveries
            || outbox.Intento >= options.Value.EffectiveMaxProcessingAttempts;
        outbox.EstadoEnvio = exhausted ? "FALLIDO" : "REINTENTO";
        outbox.ErrorCode = preparationFailure?.ErrorCode ?? "EMAIL_PROVIDER_REJECTED";
        outbox.ErrorMessage = preparationFailure is null ? "El proveedor no acepto la solicitud de envio."
            : "No fue posible preparar todos los adjuntos autorizados. No se envio el correo.";
        outbox.LastAttemptAt = DateTime.UtcNow;
        if (exhausted) outbox.FailedAt = DateTime.UtcNow;
        var failed = await EmailWorkerTelemetry.MeasureAsync("persist", () => repository.ActualizarEstadoOutboxCondicionalAsync(outbox, "ENVIANDO", outbox.Intento, alias, ct));
        return new(false, exhausted && failed.success && failed.data, "provider_rejected");
    }
}
