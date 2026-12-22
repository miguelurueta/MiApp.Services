using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.DocumentProcessing.Core;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingDispatcher
{
    Task<long> RunPageAsync(string serverAlias, long afterId = 0, CancellationToken token = default);
}

/// <summary>Recupera intenciones y despacha trabajos nativos con leases, política y capacidad del catálogo seleccionado.</summary>
/// <param name="integration">Mapa de ámbitos y habilitación del núcleo.</param>
/// <param name="settings">Lote, leases y límites del dispatcher.</param>
/// <param name="identities">Identidad canónica del documento en servidor.</param>
/// <param name="policies">Políticas vigentes para revalidación.</param>
/// <param name="policyResolver">Herencia y huella de la configuración seleccionada.</param>
/// <param name="configurations">Catálogo OCR compatible con intenciones anteriores.</param>
/// <param name="dispatches">Reservas y confirmación transaccional de trabajos.</param>
/// <param name="sources">Verificación del conjunto y resolución física segura.</param>
/// <param name="processing">Creación de trabajos del procesador existente.</param>
/// <param name="results">Reconciliación de resultados y artefactos.</param>
/// <param name="logger">Diagnóstico seguro de la ejecución asíncrona.</param>
/// <param name="configuracionesOffice">Catálogo Office de DI para intenciones Office.</param>
public sealed class StorageProcessingDispatcher(IOptions<StorageProcessingOptions> integration,
    IOptions<StorageProcessingDispatchOptions> settings, IStorageProcessingIdentityResolver identities,
    IStorageProcessingPolicyRepository policies, IStorageProcessingPolicyResolver policyResolver,
    IOcrConfigurationRepository configurations, IStorageProcessingDispatchRepository dispatches,
    IStorageProcessingFileSourceResolver sources, IDocumentProcessingService processing,
    IStorageProcessingResultService results, ILogger<StorageProcessingDispatcher> logger,
    IOfficeConfigurationRepository? configuracionesOffice = null) : IStorageProcessingDispatcher
{
    /// <summary>Recorre una página de intenciones del alias, revalida perfil/política y adquiere reservas sin duplicar trabajos.</summary>
    /// <param name="serverAlias">Alias permitido por configuración de integración.</param>
    /// <param name="afterId">Último ID recorrido por el host.</param>
    /// <param name="token">Cancelación de adquisición y procesamiento.</param>
    /// <returns>Cursor de continuación o cero cuando se agotó la página.</returns>
    /// <remarks>RunPageAsync implementa IStorageProcessingDispatcher y conserva el contrato del host; excepción LEG-07.</remarks>
    public async Task<long> RunPageAsync(string serverAlias, long afterId = 0, CancellationToken token = default)
    {
        if (!integration.Value.Enabled || !settings.Value.Enabled) return 0;
        serverAlias=serverAlias.Trim().ToLowerInvariant();
        if (!integration.Value.BaseScopes.TryGetValue(serverAlias, out var key)) return 0;
        ValidateOptions(settings.Value);
        var scope = new StorageProcessingScope(serverAlias, key);
        var page = await dispatches.PageAsync(scope, afterId, settings.Value.BatchSize, token);
        foreach (var row in page) {
            token.ThrowIfCancellationRequested();
            try {
                var identity = await identities.ResolveAsync(serverAlias, row.Cabinet, row.DocumentId, token);
                var effective = await ResolverPoliticaIntencionAsync(identity, row, token);
                var claim = await dispatches.ClaimAsync(identity, row.Id, row.Revision, effective, "storage-worker:" + Guid.NewGuid().ToString("N"),
                    settings.Value.LeaseSeconds, settings.Value.MaxConcurrentDocuments, token);
                if (claim is not null) await RunClaim(claim, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) {
                logger.LogWarning("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    row.RequestId, row.Id, "claim", "Acquire", Code(error), "pending");
            }
        }
        return page.Count == settings.Value.BatchSize ? page[^1].Id : 0;
    }

    /// <summary>Revalida configuración por formato y conserva el snapshot para reconciliar hijos cuando no se permite crear otros.</summary>
    /// <param name="identity">Documento canónico del ámbito.</param>
    /// <param name="row">Intención con snapshot original del conjunto.</param>
    /// <param name="token">Cancelación de consultas de configuración.</param>
    /// <returns>Política actual o política retenida para reconciliación; una pausa no exige perfil activo.</returns>
    private async Task<StorageProcessingEffectivePolicy> ResolverPoliticaIntencionAsync(StorageProcessingIdentity identity, StorageProcessingIntent row, CancellationToken token)
    {
        var basis = await policies.GetAsync(identity.Scope, "", token);
        var cabinet = await policies.GetAsync(identity.Scope, identity.Cabinet, token);
        var enabled = cabinet?.Mode == "enabled" || (cabinet?.Mode ?? "inherit") == "inherit" && basis?.Mode == "enabled";
        if (!enabled || basis?.Paused == true || cabinet?.Paused == true) {
            // Paused work must not require an active engine just to remain paused
            // or reconcile a child that was already running.
            return new(enabled, basis?.Paused == true || cabinet?.Paused == true, cabinet?.ProfileKey ?? basis?.ProfileKey,
                null, basis?.MaxBytes, basis?.MaxPages, basis?.Revision ?? 0, cabinet?.Revision ?? 0);
        }
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(row.PolicySnapshot)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        var extension = Path.GetExtension(snapshot.Files.First(f => f.Ordinal == 0).LogicalFileId).TrimStart('.').ToLowerInvariant();
        try {
            return await SeleccionPerfilProcesamientoAlmacenamiento.ResolverPoliticaPorFormatoAsync(
                identity.Scope, extension, basis, cabinet, configurations, configuracionesOffice, policyResolver, token);
        }
        catch (StorageProcessingException error) when (error.Code == "STORAGE_PROCESSING_PROFILE_INVALID") {
            // An inactive provider blocks new work. Retain enough policy context
            // to reconcile a child that was queued under the previous policy.
            return new(enabled, false, row.ProfileKey, row.ProfileVersion, snapshot.Policy.MaxBytes, snapshot.Policy.MaxPages, basis?.Revision ?? 0, cabinet?.Revision ?? 0) { ProcessorType = snapshot.Policy.ProcessorType };
        }
    }

    private async Task RunClaim(StorageProcessingClaim claim, CancellationToken hostToken)
    {
        using var heartbeatStop = new CancellationTokenSource();
        using var processingStop = CancellationTokenSource.CreateLinkedTokenSource(hostToken);
        var heartbeat = Heartbeat(claim, heartbeatStop.Token, processingStop);
        var clock = Stopwatch.StartNew();
        try {
            await Process(claim, processingStop.Token);
        }
        catch (OperationCanceledException) {
            if (hostToken.IsCancellationRequested)
                await dispatches.ReleaseAsync(claim, errorCode: "STORAGE_PROCESSING_SHUTDOWN", token: CancellationToken.None);
            // A failed heartbeat cannot authorize release by an expired owner.
        }
        catch (Exception error) {
            var code = Code(error);
            if (code == "STORAGE_PROCESSING_LEASE_LOST") return;
            if (code is "STORAGE_PROCESSING_DOCUMENT_BUSY" or "STORAGE_PROCESSING_PROVIDER_BUSY" or "STORAGE_PROCESSING_POLICY_CHANGED") {
                await dispatches.ReleaseAsync(claim, token: CancellationToken.None, retryAfterSeconds: 5);
                logger.LogInformation("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs}",
                    claim.Intent.RequestId, claim.Intent.Id, "dispatch", "AwaitCapacity", code, "pending", clock.ElapsedMilliseconds);
                return;
            }
            if (code is "STORAGE_PROCESSING_PHYSICAL_CHANGED" or "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE" or "STORAGE_PROCESSING_REPARSE_POINT")
                await dispatches.ReleaseAsync(claim, "obsolete", code, token: CancellationToken.None);
            else {
                var failures = await dispatches.ConsecutiveFailuresAsync(claim.Identity, claim.Intent.Id, settings.Value.MaxTransientAttempts, CancellationToken.None);
                var retry = IsTransient(error) && failures + 1 < settings.Value.MaxTransientAttempts;
                var delay = Math.Min(settings.Value.MaxBackoffSeconds, 1 << Math.Min(failures + 1, 20));
                await dispatches.ReleaseAsync(claim, retry ? null : "failed", code,
                    token: CancellationToken.None, retryAfterSeconds: retry ? delay : null);
            }
            logger.LogWarning("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs}",
                claim.Intent.RequestId, claim.Intent.Id, "dispatch", "ProcessDocument", code, "failed", clock.ElapsedMilliseconds);
        }
        finally {
            heartbeatStop.Cancel();
            try { await heartbeat; } catch (OperationCanceledException) { }
        }
    }

    private async Task Heartbeat(StorageProcessingClaim claim, CancellationToken stop, CancellationTokenSource processingStop)
    {
        try {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, settings.Value.LeaseSeconds / 3)));
            while (await timer.WaitForNextTickAsync(stop)) {
                if (!await dispatches.RenewAsync(claim, settings.Value.LeaseSeconds, stop)) { processingStop.Cancel(); return; }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch { processingStop.Cancel(); }
    }

    private async Task Process(StorageProcessingClaim claim, CancellationToken token)
    {
        await sources.VerifySetAsync(claim, token);
        var after = 0L; var ready = 0; var failed = 0; var unsupported = 0;
        while (true) {
            var page = await dispatches.FilePageAsync(claim.Identity, claim.Intent.Id, after, 100, token);
            if (page.Count == 0) break;
            foreach (var file in page) {
                token.ThrowIfCancellationRequested();
                var result = await results.InspectFileAsync(claim, file, true, token);
                if (result.Availability == "failed") {
                    var retry = await dispatches.RetryFailedChildAsync(claim, file.Id, settings.Value.MaxTransientAttempts, settings.Value.MaxBackoffSeconds, token);
                    if (retry.State is "waiting" or "paused" or "retry_pending") {
                        await dispatches.ReleaseAsync(claim, errorCode: retry.State == "waiting" ? "STORAGE_PROCESSING_RETRY_WAITING" : null,
                            token: token, retryAfterSeconds: retry.DelaySeconds);
                        return;
                    }
                }
                if (result.Availability == "pending") {
                    if (!claim.CanCreateJobs) {
                        await dispatches.ReleaseAsync(claim, token: token); return;
                    }
                    await processing.CreateStorageJobAsync(claim, file, token);
                    // At most one active child per document/profile slot.
                    await results.InspectFileAsync(claim, file, true, token);
                    await dispatches.ReleaseAsync(claim, token: token); return;
                }
                if (result.Availability is "processing" or "pending") { await dispatches.ReleaseAsync(claim, token: token); return; }
                if (result.Availability == "ready") ready++;
                else if (result.Availability == "unsupported") unsupported++;
                else failed++;
            }
            after = page[^1].Id;
        }
        if (ready + failed + unsupported == 0) throw new StorageProcessingException("STORAGE_PROCESSING_MANIFEST_REQUIRED");
        await sources.VerifySetAsync(claim, token);
        var complete = failed == 0 && unsupported == 0;
        var errorCode = complete ? null : ready > 0 ? "STORAGE_PROCESSING_PARTIAL"
            : unsupported > 0 && failed == 0 ? "STORAGE_PROCESSING_UNSUPPORTED_FILES" : "STORAGE_PROCESSING_EXTRACTION_FAILED";
        var published = await dispatches.ReleaseAsync(claim, complete ? "completed" : "failed", errorCode, token: token);
        logger.LogInformation("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} metaStatus={MetaStatus} readyFiles={ReadyFiles} failedFiles={FailedFiles} unsupportedFiles={UnsupportedFiles}",
            claim.Intent.RequestId, claim.Intent.Id, "publication", "FinalizeDocument", published ? complete ? "completed" : "partial" : "lease_lost", ready, failed, unsupported);
    }

    public static void ValidateOptions(StorageProcessingDispatchOptions options)
    {
        if (options.BatchSize is < 1 or > 100 || options.LeaseSeconds is < 10 or > 3600 || options.MaxConcurrentDocuments is < 1 or > 1000
            || options.MaxTransientAttempts is < 1 or > 100 || options.MaxBackoffSeconds is < 1 or > 3600)
            throw new StorageProcessingException("STORAGE_PROCESSING_DISPATCH_OPTIONS_INVALID");
    }

    public static string Code(Exception error)
    {
        for (Exception? item = error; item is not null; item = item.InnerException)
            if (item is StorageProcessingException known) return known.Code;
        return "STORAGE_PROCESSING_DISPATCH_FAILED";
    }

    public static bool IsTransient(Exception error)
    {
        for (Exception? item = error; item is not null; item = item.InnerException) {
            if (item is TimeoutException) return true;
            if (item is StorageProcessingException known && known.Code is "STORAGE_PROCESSING_DOCUMENT_BUSY" or "STORAGE_PROCESSING_POLICY_CHANGED") return true;
            var number = item.GetType().GetProperty("Number")?.GetValue(item);
            if (number is int value && value is 1040 or 1042 or 1047 or 1158 or 1159 or 1160 or 1161 or 1205 or 1213 or 2006 or 2013) return true;
        }
        return false;
    }
}
