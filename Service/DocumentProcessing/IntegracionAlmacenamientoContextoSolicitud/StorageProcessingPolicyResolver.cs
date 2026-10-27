using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.Ocr;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingPolicyResolver
{
    StorageProcessingEffectivePolicy Resolve(StorageProcessingPolicy? basePolicy, StorageProcessingPolicy? cabinetPolicy, OcrProfileConfig? profile, OcrEngineConfig? engine);
}

public sealed class StorageProcessingPolicyResolver : IStorageProcessingPolicyResolver
{
    public StorageProcessingEffectivePolicy Resolve(StorageProcessingPolicy? basePolicy, StorageProcessingPolicy? cabinetPolicy, OcrProfileConfig? profile, OcrEngineConfig? engine)
    {
        if (basePolicy is not null && (basePolicy.Cabinet != "" || basePolicy.Mode is not ("enabled" or "disabled")))
            throw new StorageProcessingException("STORAGE_PROCESSING_BASE_POLICY_INVALID");
        if (cabinetPolicy is not null && (string.IsNullOrWhiteSpace(cabinetPolicy.Cabinet) || cabinetPolicy.Mode is not ("inherit" or "enabled" or "disabled")))
            throw new StorageProcessingException("STORAGE_PROCESSING_CABINET_POLICY_INVALID");
        if (basePolicy is not null && cabinetPolicy is not null && basePolicy.ScopeKey != cabinetPolicy.ScopeKey)
            throw new StorageProcessingException("STORAGE_PROCESSING_POLICY_SCOPE_MISMATCH");
        var mode = cabinetPolicy?.Mode ?? "inherit";
        var enabled = mode == "enabled" || mode == "inherit" && basePolicy?.Mode == "enabled";
        var paused = basePolicy?.Paused == true || cabinetPolicy?.Paused == true;
        var profileKey = cabinetPolicy?.ProfileKey ?? basePolicy?.ProfileKey;
        var maxBytes = Min(basePolicy?.MaxBytes, cabinetPolicy?.MaxBytes);
        var maxPages = Min(basePolicy?.MaxPages, cabinetPolicy?.MaxPages);
        if (maxBytes == 0 || maxPages <= 0) throw new StorageProcessingException("STORAGE_PROCESSING_LIMIT_INVALID");
        if (!enabled) return new(false, paused, profileKey, null, maxBytes, maxPages, basePolicy?.Revision ?? 0, cabinetPolicy?.Revision ?? 0);
        if (profile is null || engine is null || !profile.IsActive || !engine.IsActive || profile.ProfileKey != profileKey || profile.EngineConfigId != engine.Id)
            throw new StorageProcessingException("STORAGE_PROCESSING_PROFILE_INVALID");
        maxBytes = Min(maxBytes, profile.MaxFileBytes);
        maxPages = Min(maxPages, profile.MaxPages);
        if (maxBytes == 0 || maxPages <= 0) throw new StorageProcessingException("STORAGE_PROCESSING_LIMIT_INVALID");
        return new(enabled, paused, profileKey, StorageProcessingCanonicalIdentity.ProfileVersion(profile, engine, maxBytes, maxPages),
            maxBytes, maxPages, basePolicy?.Revision ?? 0, cabinetPolicy?.Revision ?? 0);
    }
    private static T? Min<T>(T? a, T? b) where T : struct, IComparable<T> =>
        !a.HasValue ? b : !b.HasValue ? a : a.Value.CompareTo(b.Value) <= 0 ? a : b;
    public static bool ShouldPausePending(string state, StorageProcessingEffectivePolicy policy) =>
        state is "ready" or "paused" && !policy.CanDispatch;
}
