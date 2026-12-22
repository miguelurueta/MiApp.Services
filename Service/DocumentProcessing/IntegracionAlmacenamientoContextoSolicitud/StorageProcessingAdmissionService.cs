using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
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

/// <summary>Coordina admisión, confirmación física y recuperación con el catálogo del procesador, sin ejecutar extractores.</summary>
/// <param name="options">Habilitación y mapa de ámbitos del servidor.</param>
/// <param name="identities">Resolución canónica de documento/gabinete/base.</param>
/// <param name="policies">Políticas persistidas del mismo ámbito.</param>
/// <param name="policyResolver">Validación común de límites y configuración por familia.</param>
/// <param name="configurations">Catálogo OCR compatible existente.</param>
/// <param name="intents">Intenciones durables e identidades idempotentes.</param>
/// <param name="manifests">Versionado del conjunto físico confirmado.</param>
/// <param name="plans">Plan documental validado de la mutación original.</param>
/// <param name="routes">Rutas del gabinete obtenidas del servidor.</param>
/// <param name="paths">Resolución segura de ubicaciones relativas.</param>
/// <param name="logger">Diagnóstico controlado sin texto ni ubicaciones.</param>
/// <param name="configuracionesOffice">Catálogo Office inyectado por DI; su ausencia no permite admitir Office.</param>
public sealed class StorageProcessingAdmissionService(
    IOptions<StorageProcessingOptions> options, IStorageProcessingIdentityResolver identities,
    IStorageProcessingPolicyRepository policies, IStorageProcessingPolicyResolver policyResolver,
    IOcrConfigurationRepository configurations, IStorageProcessingIntentRepository intents,
    IStorageProcessingManifestRepository manifests, IStoragePlanBuilder plans,
    IStorageRouteRepository routes, IStoragePathResolver paths,
    ILogger<StorageProcessingAdmissionService> logger, IOfficeConfigurationRepository? configuracionesOffice = null) : IStorageProcessingAdmissionService
{
    /// <summary>Prepara un snapshot de admisión con perfil compatible; no inicia trabajo físico dentro de la petición.</summary>
    /// <param name="context">Contexto autorizado de la operación de almacenamiento.</param>
    /// <param name="reservation">Identidad documental reservada por la mutación.</param>
    /// <param name="token">Cancelación antes de describir o preparar la admisión.</param>
    /// <returns>Tarea que deja la admisión en el contexto para enlistarla en la transacción original.</returns>
    /// <remarks>PrepareAsync implementa IStorageProcessingAdmissionService; excepción de compatibilidad LEG-07.</remarks>
    public async Task PrepareAsync(StorageContext context, StorageIdentityReservationResult reservation, CancellationToken token = default)
    {
        context.ProcessingAdmission = null;
        if (!options.Value.Enabled) { Decision(context, "integration_disabled"); return; }
        var identity = await identities.ResolveAsync(context.DefaultDbAlias, context.NombreGabinete, reservation.Identity.IdAlmacen, token);
        var policy = await ResolverPoliticaDocumentoAsync(identity, context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension ?? "", token);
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
    /// <summary>Confirma el conjunto físico después del commit de almacenamiento utilizando la política vigente.</summary>
    /// <param name="context">Contexto que conserva la intención enlistada.</param>
    /// <param name="token">Cancelación de la confirmación.</param>
    /// <returns>Tarea completada sin trabajo si no hubo intención enlistada.</returns>
    /// <remarks>ConfirmAsync conserva el contrato de IStorageProcessingAdmissionService; excepción LEG-07.</remarks>
    public async Task ConfirmAsync(StorageContext context, CancellationToken token = default)
    {
        if (context.ProcessingAdmission is not { IntentId: > 0 } admission) return;
        var row = await intents.GetAsync(admission.Identity, admission.IntentId, token);
        if (row is not null) await ConfirmarAdmisionDocumentoAsync(row, admission.Identity, token);
    }
    public async Task CancelAsync(StorageContext context, CancellationToken token = default)
    {
        if (context.ProcessingAdmission is not { IntentId: > 0 } admission) return;
        if (!await intents.CancelAtomicAsync(admission.Identity, admission.IntentId, token))
            throw new StorageProcessingException("STORAGE_PROCESSING_CANCELLATION_CONFLICT");
    }
    /// <summary>Recupera una página de admisiones pendientes sin asumir completitud de un barrido ni perder causas operativas.</summary>
    /// <param name="serverAlias">Alias configurado del servidor.</param>
    /// <param name="afterId">Último ID confirmado del recorrido previo.</param>
    /// <param name="token">Cancelación del ciclo del worker.</param>
    /// <returns>Cantidad confirmada y cursor de continuación de la página acotada.</returns>
    /// <remarks>ReconcileAsync conserva el contrato de recuperación existente; excepción LEG-07.</remarks>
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
                if (await ConfirmarAdmisionDocumentoAsync(row, identity, token)) count++;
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
    /// <summary>Verifica el snapshot físico y materializa una admisión pendiente con el perfil vigente de su formato.</summary>
    /// <param name="row">Intención pendiente recuperada del mismo ámbito.</param>
    /// <param name="identity">Identidad documental canónica acreditada.</param>
    /// <param name="token">Cancelación de lecturas y confirmación.</param>
    /// <returns>True tras confirmar; false ante estado no pendiente, snapshot antiguo, documento desaparecido o ruta ausente.</returns>
    private async Task<bool> ConfirmarAdmisionDocumentoAsync(StorageProcessingIntent row, StorageProcessingIdentity identity, CancellationToken token)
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
        var currentPolicy = await ResolverPoliticaDocumentoAsync(identity, Path.GetExtension(snapshot.Files[0].LogicalFileId), token);
        var stored = await manifests.RegisterAsync(identity, manifest, row.AdmissionKey, token);
        await intents.MaterializeAsync(identity, row.Id, row.Revision, stored.Id, currentPolicy, token);
        logger.LogInformation("StorageProcessing requestId={RequestId} intentId={IntentId} stage={Stage} operation={Operation} metaStatus={MetaStatus}", row.RequestId, row.Id, "confirmation", "Materialize", "success");
        return true;
    }
    /// <summary>Resuelve políticas persistidas y selecciona OCR u Office por el formato del documento.</summary>
    /// <param name="identity">Documento y ámbito previamente autorizados.</param>
    /// <param name="extension">Extensión física con o sin punto.</param>
    /// <param name="token">Cancelación de las consultas de configuración.</param>
    /// <returns>Política efectiva del catálogo correspondiente o rechazo controlado de perfil incompatible.</returns>
    private async Task<StorageProcessingEffectivePolicy> ResolverPoliticaDocumentoAsync(StorageProcessingIdentity identity, string extension, CancellationToken token)
    {
        var basePolicy = await policies.GetAsync(identity.Scope, "", token);
        var cabinetPolicy = await policies.GetAsync(identity.Scope, identity.Cabinet, token);
        return await SeleccionPerfilProcesamientoAlmacenamiento.ResolverPoliticaPorFormatoAsync(
            identity.Scope, extension, basePolicy, cabinetPolicy, configurations, configuracionesOffice, policyResolver, token);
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
    /// <summary>Reconoce acompañantes históricos de cuatro dígitos y archivos reales de cinco dígitos sin deducir formato ni página.</summary>
    /// <param name="nombreArchivo">Nombre o ruta del archivo cuyo sufijo se contrasta.</param>
    /// <returns>True solo para una extensión de cuatro o cinco dígitos ASCII; el contenido se acredita después por firma.</returns>
    public static bool EsArchivoAcompananteNumerado(string nombreArchivo)
    {
        var extension = Path.GetExtension(nombreArchivo).TrimStart('.');
        return extension.Length is 4 or 5 && extension.All(char.IsAsciiDigit);
    }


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
    /// <summary>Verifica XML y conjunto completo contra el snapshot, rechazando cambios y acompañantes extra de cuatro o cinco dígitos.</summary>
    /// <param name="snapshot">Conjunto y hashes admitidos, con ruta relativa y XML requerido.</param>
    /// <param name="root">Raíz de almacenamiento acreditada por el servidor.</param>
    /// <param name="paths">Resolutor de rutas acotadas a la raíz.</param>
    /// <param name="token">Cancelación de lectura y hashes.</param>
    /// <returns>Descriptor canónico si todos los archivos permanecen completos y equivalentes.</returns>
    /// <remarks>VerifyAsync conserva el contrato usado por confirmación, recuperación y lector común.</remarks>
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
            if (EsArchivoAcompananteNumerado(candidate) && !expectedNames.Contains(name))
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
