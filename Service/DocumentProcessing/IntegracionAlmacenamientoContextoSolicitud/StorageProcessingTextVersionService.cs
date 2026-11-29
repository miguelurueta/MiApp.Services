using System.Text.Json;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Comprueba vigencia para lectura sin usar gates de activación ni mutaciones de admisión.</summary>
public interface IStorageProcessingTextVersionService
{
    /// <summary>Verifica última intención, existencia y conjunto físico sin marcar obsolete ni crear trabajo.</summary>
    /// <param name="identity">Identidad documental autorizada por el caso de uso.</param>
    /// <param name="intent">Intención que se pretende leer.</param>
    /// <param name="cancellationToken">Cancelación de comprobaciones y hashing.</param>
    /// <returns>True si la extracción corresponde al conjunto vigente; false para versión sustituida o ausente.</returns>
    Task<bool> VerificarVersionAsync(StorageProcessingIdentity identity, StorageProcessingIntent intent, CancellationToken cancellationToken = default);
}

/// <summary>Reutiliza verificación física pura y conserva la lectura con OCR apagado, sin depender de IsCurrentAsync.</summary>
/// <param name="intents">Lecturas de intención y existencia del documento.</param>
/// <param name="sources">Verificador existente del conjunto físico confirmado, sin resolver copias de trabajo.</param>
public sealed class StorageProcessingTextVersionService(IStorageProcessingIntentRepository intents,
    IStorageProcessingFileSourceResolver sources) : IStorageProcessingTextVersionService
{
    /// <summary>Compara la identidad y el manifiesto real y revalida la última versión al terminar.</summary>
    /// <param name="identity">Ámbito, gabinete y documento acreditados.</param>
    /// <param name="intent">Intención candidata del mismo documento.</param>
    /// <param name="cancellationToken">Cancelación del acceso a datos y archivos.</param>
    /// <returns>Vigencia comprobada o false para un conjunto sustituido; errores de configuración/datos conservan su causa.</returns>
    public async Task<bool> VerificarVersionAsync(StorageProcessingIdentity identity, StorageProcessingIntent intent, CancellationToken cancellationToken = default)
    {
        if (intent.ScopeKey != identity.Scope.ScopeKey || intent.Cabinet != identity.Cabinet || intent.DocumentId != identity.DocumentId)
            throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_CONFLICT");
        if (intent.ManifestId is null || intent.ContentVersion is null || intent.Status is "waiting_physical_confirmation" or "obsolete" or "cancelled") return false;
        var latest = await intents.LatestAsync(identity, cancellationToken);
        if (latest?.Id != intent.Id || latest.ContentVersion != intent.ContentVersion || latest.Status is "obsolete" or "cancelled"
            || !await intents.DocumentExistsAsync(identity, cancellationToken)) return false;
        StorageProcessingAdmissionSnapshot snapshot;
        try
        {
            snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(intent.PolicySnapshot)
                ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        }
        catch (JsonException error) { throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID", error); }
        if (snapshot.Version != 2) throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        var claim = new StorageProcessingClaim(identity, intent, snapshot.Policy, "authorized-text-reader", intent.Revision, 0, 1, CanCreateJobs: false);
        try { await sources.VerifySetAsync(claim, cancellationToken); }
        catch (StorageProcessingException error) when (error.Code is "STORAGE_PROCESSING_PHYSICAL_CHANGED" or "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE" or "STORAGE_PROCESSING_REPARSE_POINT") { return false; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
        latest = await intents.LatestAsync(identity, cancellationToken);
        return latest?.Id == intent.Id && latest.ContentVersion == intent.ContentVersion
            && latest.Status is not ("obsolete" or "cancelled" or "waiting_physical_confirmation")
            && await intents.DocumentExistsAsync(identity, cancellationToken);
    }
}
