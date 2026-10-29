using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingAdmissionService
{
    Task PrepareAsync(StorageContext context, StorageIdentityReservationResult reservation, CancellationToken token = default);
    Task EnlistAsync(StorageContext context, IDbConnection connection, IDbTransaction transaction, CancellationToken token = default);
    Task ConfirmAsync(StorageContext context, CancellationToken token = default);
    Task CancelAsync(StorageContext context, CancellationToken token = default);
    Task<StorageProcessingRecoveryPage> ReconcileAsync(string serverAlias, long afterId = 0, CancellationToken token = default);
    Task RevalidateAfterMutationAsync(string serverAlias, string cabinet, long documentId, string requestId, CancellationToken token = default);
    Task<bool> IsCurrentAsync(string serverAlias, string cabinet, long documentId, long jobId, CancellationToken token = default);
}

public sealed class StorageProcessingAdmissionService(
    IOptions<StorageProcessingOptions> options, IStorageProcessingIdentityResolver identities,
    IStorageProcessingPolicyRepository policies, IStorageProcessingPolicyResolver policyResolver,
    IOcrConfigurationRepository configurations, IStorageProcessingIntentRepository intents,
    IStorageProcessingManifestRepository manifests, IStoragePlanBuilder plans,
    IStorageRouteRepository routes, IStoragePathResolver paths,
    ILogger<StorageProcessingAdmissionService> logger) : IStorageProcessingAdmissionService
{
    public async Task PrepareAsync(StorageContext context, StorageIdentityReservationResult reservation, CancellationToken token = default)
    {
        context.ProcessingAdmission = null;
        if (!options.Value.Enabled) { Decision(context, "integration_disabled"); return; }
        var identity = await identities.ResolveAsync(context.DefaultDbAlias, context.NombreGabinete, reservation.Identity.IdAlmacen, token);
        var policy = await ResolvePolicy(identity, context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension ?? "", token);
        if (!policy.Enabled) { Decision(context, "policy_disabled"); return; }
        // Hash before the transaction opens. The confirmed copy must match these exact bytes.
        var plan = await plans.BuildFilePlanAsync(context, new() { IdentityReservation = reservation });
        var files = new List<StorageProcessingFile>();
        for (var i = 0; i < plan.ArchivosOrigen.Count; i++) {
            var name = i == 0 ? plan.NombreArchivoPrincipal : Path.GetFileNameWithoutExtension(plan.NombreArchivoPrincipal) + "." + (i - 1).ToString("D4", CultureInfo.InvariantCulture);
            files.Add(await Describe(i, name, plan.ArchivosOrigen[i], token));
        }
        var relativeDirectory = Path.GetRelativePath(plan.StorageRoot, plan.RutaFinal).Replace('\\', '/');
        var snapshot = new StorageProcessingAdmissionSnapshot(2, policy, relativeDirectory, plan.NombreXml, files);
        StorageProcessingPhysicalManifest.Validate(snapshot);
        context.ProcessingAdmission = new() { Identity = identity, Snapshot = snapshot, StorageOperationId = context.RequestId };
        Decision(context, "admission_required");
    }

    public async Task EnlistAsync(StorageContext context, IDbConnection connection, IDbTransaction transaction, CancellationToken token = default)
    {
        if (context.ProcessingAdmission is not { } admission) return;
        var row = await intents.RegisterEnlistedAsync(admission, context.RequestId, connection, transaction, token);
        admission.IntentId = row.Id;
    }
    public async Task ConfirmAsync(StorageContext context, CancellationToken token = default)
    {
        if (context.ProcessingAdmission is not { IntentId: > 0 } admission) return;
        var row = await intents.GetAsync(admission.Identity, admission.IntentId, token);
        if (row is not null) await Confirm(row, admission.Identity, token);
    }
    public async Task CancelAsync(StorageContext context, CancellationToken token = default)
    {
        if (context.ProcessingAdmission is not { IntentId: > 0 } admission) return;
        if (!await intents.CancelAtomicAsync(admission.Identity, admission.IntentId, token))
            throw new StorageProcessingException("STORAGE_PROCESSING_CANCELLATION_CONFLICT");
    }
    public async Task<StorageProcessingRecoveryPage> ReconcileAsync(string serverAlias, long afterId = 0, CancellationToken token = default)
    {
        if (!options.Value.Enabled) return new(0, 0);
        if (!options.Value.BaseScopes.TryGetValue(serverAlias, out var scopeKey)) return new(0, 0);
        var scope = new StorageProcessingScope(serverAlias, scopeKey);
        var count = 0;
        // One bounded page per hosted tick. The caller can explicitly pass the last cursor for full traversal.
        var rows = await intents.PendingPageAsync(scope, afterId, Math.Clamp(options.Value.ReconciliationBatchSize, 1, 1000), token);
        foreach (var row in rows) {
            token.ThrowIfCancellationRequested();
            try {
                var identity = await identities.ResolveAsync(serverAlias, row.Cabinet, row.DocumentId, token);
                if (await Confirm(row, identity, token)) count++;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { logger.LogWarning("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} errorCode={ErrorCode}", row.RequestId, row.Id, "reconciliation", "Confirm", "STORAGE_PROCESSING_RECOVERY_PENDING"); }
        }
        return new(count, rows.Count == Math.Clamp(options.Value.ReconciliationBatchSize, 1, 1000) ? rows[^1].Id : 0);
    }
    // Observation runs after a successful mutation. It must not turn an already
    // committed delete/replacement into an HTTP error. Reads still fail closed.
    public async Task RevalidateAfterMutationAsync(string serverAlias, string cabinet, long documentId, string requestId, CancellationToken token = default)
    {
        if (!options.Value.Enabled) return;
        try {
            var identity = await identities.ResolveAsync(serverAlias, cabinet, documentId, token);
            var row = await intents.LatestAsync(identity, token);
            if (row is null || row.Status is "cancelled" or "obsolete") return;
            var unchanged = false;
            if (await intents.DocumentExistsAsync(identity, token)) {
                var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(row.PolicySnapshot);
                if (snapshot is null || snapshot.Version != 2) return;
                var route = await routes.GetRouteAsync(identity.Cabinet, identity.Scope.Alias);
                if (route is null) return;
                try {
                    await StorageProcessingPhysicalManifest.VerifyAsync(snapshot, route.RutaAlmacenamiento, paths, token);
                    unchanged = true;
                }
                catch (StorageProcessingException error) when (error.Code is "STORAGE_PROCESSING_PHYSICAL_CHANGED" or "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE") { }
            }
            if (!unchanged)
                await intents.TransitionAsync(identity, row.Id, row.Revision, row.Status, "obsolete", new(VersionReplaced: true), token: token);
        }
        catch {
            logger.LogWarning("StorageProcessing requestId={RequestId} stage={Stage} operation={Operation} metaStatus={MetaStatus} errorCode={ErrorCode}",
                requestId, "mutation", "RevalidateVersion", "pending", "STORAGE_PROCESSING_REVALIDATION_PENDING");
        }
    }
    public async Task<bool> IsCurrentAsync(string serverAlias, string cabinet, long documentId, long jobId, CancellationToken token = default)
    {
        if (!options.Value.Enabled) return true;
        var identity = await identities.ResolveAsync(serverAlias, cabinet, documentId, token);
        var row = await intents.LatestAsync(identity, token);
        if (row is null) return true; // Existing non-admitted documents retain their old read behavior.
        if (row.Status is not ("ready" or "paused" or "dispatched" or "completed")
            && !(row.Status == "failed" && row.LastErrorCode == "STORAGE_PROCESSING_PARTIAL")) return false;
        if (!await intents.IsJobLinkedAsync(identity, row.Id, jobId, token)) return false;
        if (!await intents.DocumentExistsAsync(identity, token)) {
            await intents.TransitionAsync(identity, row.Id, row.Revision, row.Status, "obsolete", new(VersionReplaced: true), token: token);
            return false;
        }
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(row.PolicySnapshot);
        if (snapshot is null || snapshot.Version != 2) return false;
        var route = await routes.GetRouteAsync(identity.Cabinet, identity.Scope.Alias);
        if (route is null) return false;
        try {
            var actual = await StorageProcessingPhysicalManifest.VerifyAsync(snapshot, route.RutaAlmacenamiento, paths, token);
            if (actual.Content.Digest == row.ContentVersion) return true;
        }
        catch (StorageProcessingException error) when (error.Code is "STORAGE_PROCESSING_PHYSICAL_CHANGED" or "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE") { }
        await intents.TransitionAsync(identity, row.Id, row.Revision, row.Status, "obsolete", new(VersionReplaced: true), token: token);
        return false;
    }
    private async Task<bool> Confirm(StorageProcessingIntent row, StorageProcessingIdentity identity, CancellationToken token)
    {
        if (row.Status != "waiting_physical_confirmation") return false;
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(row.PolicySnapshot);
        if (snapshot is null || snapshot.Version != 2) return false; // Do not guess recovery data for older admissions.
        if (!await intents.DocumentExistsAsync(identity, token)) {
            await intents.CancelPendingAsync(identity, row.Id, row.Revision, token); return false;
        }
        var route = await routes.GetRouteAsync(identity.Cabinet, identity.Scope.Alias);
        if (route is null) return false;
        var manifest = await StorageProcessingPhysicalManifest.VerifyAsync(snapshot, route.RutaAlmacenamiento, paths, token);
        var currentPolicy = await ResolvePolicy(identity, Path.GetExtension(snapshot.Files[0].LogicalFileId), token);
        var stored = await manifests.RegisterAsync(identity, manifest, row.AdmissionKey, token);
        await intents.MaterializeAsync(identity, row.Id, row.Revision, stored.Id, currentPolicy, token);
        logger.LogInformation("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} metaStatus={MetaStatus}", row.RequestId, row.Id, "confirmation", "Materialize", "success");
        return true;
    }
    private async Task<StorageProcessingEffectivePolicy> ResolvePolicy(StorageProcessingIdentity identity, string extension, CancellationToken token)
    {
        var basePolicy = await policies.GetAsync(identity.Scope, "", token);
        var cabinetPolicy = await policies.GetAsync(identity.Scope, identity.Cabinet, token);
        var mode = cabinetPolicy?.Mode ?? "inherit";
        if (!(mode == "enabled" || mode == "inherit" && basePolicy?.Mode == "enabled"))
            return policyResolver.Resolve(basePolicy, cabinetPolicy, null, null);
        var profileKey = cabinetPolicy?.ProfileKey ?? basePolicy?.ProfileKey;
        var profile = await configurations.GetActiveProfileAsync(identity.Scope.Alias, MiApp.Services.Service.DocumentProcessing.Core.OcrDocumentProcessorAdapter.ResolveOcrSourceKind(extension), extension.TrimStart('.').ToLowerInvariant(), profileKey);
        var engine = profile is null ? null : await configurations.GetActiveEngineAsync(identity.Scope.Alias, profile.EngineConfigId);
        return policyResolver.Resolve(basePolicy, cabinetPolicy, profile, engine);
    }
    private void Decision(StorageContext context, string decision) => logger.LogInformation(
        "StorageProcessing requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} decision={Decision}",
        context.RequestId, context.UsuarioId, "admission", "ResolvePolicy", decision);
    internal static async Task<StorageProcessingFile> Describe(int ordinal, string name, string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var size = checked((ulong)stream.Length);
        var hash = Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token));
        return new(ordinal, name, hash, size);
    }
}

public static class StorageProcessingPhysicalManifest
{
    public static void Validate(StorageProcessingAdmissionSnapshot snapshot)
    {
        if (snapshot.Version != 2 || !SafeRelative(snapshot.RelativeDirectory) || !SafeName(snapshot.RequiredXml)
            || snapshot.Files.Any(f => !SafeName(f.LogicalFileId)))
            throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        StorageProcessingManifestVersion.Compute(snapshot.Files);
    }
    private static bool SafeName(string value) => !string.IsNullOrWhiteSpace(value) && value is not ("." or "..")
        && !value.Contains(':') && !value.Contains('/') && !value.Contains('\\') && value.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;
    private static bool SafeRelative(string value) => !string.IsNullOrWhiteSpace(value) && !Path.IsPathRooted(value)
        && value.Replace('\\','/').Split('/').All(SafeName);
    public static async Task<StorageProcessingManifestDescriptor> VerifyAsync(StorageProcessingAdmissionSnapshot snapshot,
        string root, IStoragePathResolver paths, CancellationToken token = default)
    {
        Validate(snapshot);
        var directory = paths.ResolveSafePath(root, snapshot.RelativeDirectory);
        // Refuse reparse points in any component, including the configured root.
        for (DirectoryInfo? part = new(directory); part is not null; part = part.Parent) {
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0) throw new StorageProcessingException("STORAGE_PROCESSING_REPARSE_POINT");
            if (string.Equals(part.FullName, Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase)) break;
        }
        var xml = Path.Combine(directory, snapshot.RequiredXml);
        if (!File.Exists(xml) || (File.GetAttributes(xml) & FileAttributes.ReparsePoint) != 0)
            throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_INCOMPLETE");
        var expectedNames = snapshot.Files.Select(f => f.LogicalFileId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var documentStem = Path.GetFileNameWithoutExtension(snapshot.Files.First(f => f.Ordinal == 0).LogicalFileId);
        // Numbered companions belong to this document's physical set. Extra companions change its version.
        foreach (var candidate in Directory.EnumerateFiles(directory, documentStem + ".*")) {
            var name = Path.GetFileName(candidate);
            var suffix = Path.GetExtension(candidate).TrimStart('.');
            if (suffix.Length == 4 && suffix.All(char.IsAsciiDigit) && !expectedNames.Contains(name))
                throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_CHANGED");
        }
        var files = new List<StorageProcessingFile>();
        foreach (var expected in snapshot.Files.OrderBy(f => f.Ordinal)) {
            var path = Path.Combine(directory, expected.LogicalFileId);
            if (!File.Exists(path) || File.Exists(path + ".tmp") || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_INCOMPLETE");
            var actual = await StorageProcessingAdmissionService.Describe(expected.Ordinal, expected.LogicalFileId, path, token);
            if (actual != expected) throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_CHANGED");
            files.Add(actual);
        }
        return StorageProcessingManifestVersion.Compute(files);
    }
}
