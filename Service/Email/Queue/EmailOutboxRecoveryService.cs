using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.Email.Queue;
using MiApp.Repository.Repositorio.Email;

namespace MiApp.Services.Service.Email.Queue;

public sealed class EmailOutboxRecoveryService
{
    private readonly IRepositorioCorreo repository;
    private readonly IServicioColaCorreo queue;
    private readonly EmailQueueOptions options;
    private readonly ILogger<EmailOutboxRecoveryService> logger;
    private readonly string databaseAlias;
    public EmailOutboxRecoveryService(IRepositorioCorreo repository, IServicioColaCorreo queue,
        IOptions<EmailQueueOptions> options, ILogger<EmailOutboxRecoveryService> logger,
        IOptions<MiApp.Services.Service.Email.EmailDispatchOptions> dispatchOptions)
    {
        this.repository = repository; this.queue = queue; this.options = options.Value; this.logger = logger;
        databaseAlias = dispatchOptions.Value.DefaultDbAlias?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(databaseAlias) || databaseAlias.Length > 120)
            throw new InvalidOperationException("El alias del despacho no es valido.");
    }

    public async Task<int> RecuperarAsync(string defaultDbAlias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!string.Equals(defaultDbAlias?.Trim(), databaseAlias, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("La recuperacion requiere el alias configurado.", nameof(defaultDbAlias));
        if (options.RecoveryStaleAfterSeconds < 60) throw new InvalidOperationException("Plazo de recuperacion invalido.");
        var pending = await repository.ObtenerOutboxPendientePublicacionAsync(options.RecoveryPageSize, defaultDbAlias, ct);
        if (!pending.success || pending.data is null) return 0;
        var recovered = 0;
        foreach (var outbox in pending.data)
        {
            ct.ThrowIfCancellationRequested();
            var previousState = outbox.EstadoEnvio;
            var previousAttempt = outbox.Intento;
            if (previousState is not ("EN_COLA" or "REINTENTO" or "PUBLICANDO" or "ENVIANDO")) continue;
            if ((outbox.LastAttemptAt ?? outbox.CreatedAt) > DateTime.UtcNow.AddSeconds(-options.RecoveryStaleAfterSeconds)) continue;
            // Copy before mutation: callers and competing readers retain their observed version.
            var claimed = System.Text.Json.JsonSerializer.Deserialize<MiApp.Models.Models.Email.RaEmailOutbox>(
                System.Text.Json.JsonSerializer.Serialize(outbox))!;
            if (previousState == "REINTENTO" && previousAttempt >= options.EffectiveMaxProcessingAttempts)
            {
                claimed.EstadoEnvio = "FALLIDO";
                claimed.ErrorCode = "EMAIL_RETRY_BUDGET_EXHAUSTED";
                claimed.ErrorMessage = "Se agoto el presupuesto de procesamiento; requiere revision.";
                claimed.FailedAt = DateTime.UtcNow;
                await repository.ActualizarEstadoOutboxCondicionalAsync(claimed, previousState, previousAttempt, defaultDbAlias, ct);
                continue;
            }
            if (previousAttempt == int.MaxValue) continue;
            var providerOutcomeUnknown = previousState == "ENVIANDO";
            claimed.EstadoEnvio = providerOutcomeUnknown ? "ENVIO_INCIERTO" : "PUBLICANDO";
            claimed.Intento = checked(previousAttempt + 1);
            claimed.LastAttemptAt = DateTime.UtcNow;
            if (providerOutcomeUnknown)
            {
                claimed.ErrorCode = "EMAIL_RECOVERY_INFLIGHT_UNCERTAIN";
                claimed.ErrorMessage = "El resultado del envio anterior requiere conciliacion antes de reintentar.";
            }
            var reserve = await repository.ActualizarEstadoOutboxCondicionalAsync(claimed, previousState, previousAttempt, defaultDbAlias, ct);
            if (!reserve.success || !reserve.data) continue;
            if (providerOutcomeUnknown)
            {
                logger.LogWarning("Expired in-flight Outbox requires reconciliation. OutboxId {OutboxId}", claimed.IdEmailOutbox);
                continue;
            }
            try
            {
                await queue.PublicarAsync(new EmailQueueMessageV1 {
                    IdEmailOutbox = claimed.IdEmailOutbox, MessageId = claimed.MessageId, CorrelationId = claimed.CorrelationId,
                    CodigoProceso = claimed.CodigoProceso ?? "", EntidadNegocio = claimed.EntidadNegocio ?? "",
                    IdEntidadNegocio = claimed.IdEntidadNegocio ?? "", NumeroRadicado = claimed.NumeroRadicado ?? "",
                    ReferenciaFuncional = claimed.ReferenciaFuncional ?? "", ProveedorEnvio = claimed.ProveedorEnvio,
                    TipoEnvio = claimed.TipoEnvio, RequiereCertificado = claimed.RequiereCertificado, CreatedAtUtc = claimed.CreatedAt }, ct);
                claimed.EstadoEnvio = "PUBLICADO";
                var saved = await repository.ActualizarEstadoOutboxCondicionalAsync(claimed, "PUBLICANDO", claimed.Intento, defaultDbAlias, ct);
                if (saved.success && saved.data) recovered++;
                else logger.LogWarning("Outbox publication state not confirmed. OutboxId {OutboxId}", claimed.IdEmailOutbox);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception)
            {
                logger.LogWarning("Outbox recovery publication failed. OutboxId {OutboxId}", claimed.IdEmailOutbox);
                claimed.EstadoEnvio = "REINTENTO";
                claimed.ErrorCode = "EMAIL_QUEUE_RECOVERY_ERROR";
                claimed.ErrorMessage = "No fue posible republicar el correo.";
                await repository.ActualizarEstadoOutboxCondicionalAsync(claimed, "PUBLICANDO", claimed.Intento, defaultDbAlias, ct);
            }
        }
        return recovered;
    }
}
