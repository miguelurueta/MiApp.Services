using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Models.Models.DocumentProcessing.Office;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Valida herencia y límites de política con el catálogo del procesador configurado.</summary>
public interface IStorageProcessingPolicyResolver
{
    /// <summary>Conserva la validación y huella OCR utilizadas por consumidores e intenciones existentes.</summary>
    /// <param name="basePolicy">Política base del ámbito o null.</param>
    /// <param name="cabinetPolicy">Override del gabinete o null.</param>
    /// <param name="profile">Perfil OCR seleccionado por clave/formato.</param>
    /// <param name="engine">Motor OCR asociado al perfil.</param>
    /// <returns>Política OCR efectiva o rechazo de configuración, ámbito o límites.</returns>
    /// <remarks>Resolve conserva la firma pública del contrato existente; excepción de compatibilidad LEG-07.</remarks>
    StorageProcessingEffectivePolicy Resolve(StorageProcessingPolicy? basePolicy, StorageProcessingPolicy? cabinetPolicy, OcrProfileConfig? profile, OcrEngineConfig? engine);

    /// <summary>Valida perfil y motor Office sin crear una configuración OCR equivalente.</summary>
    /// <param name="politicaBase">Política base del ámbito o null.</param>
    /// <param name="politicaGabinete">Override del gabinete o null.</param>
    /// <param name="perfil">Perfil Office seleccionado por clave y formato.</param>
    /// <param name="motor">Motor Office asociado.</param>
    /// <returns>Política con huella Office y límites de entrada del ámbito; no confunde límite de conversión con tamaño de entrada.</returns>
    StorageProcessingEffectivePolicy ResolverPoliticaOffice(StorageProcessingPolicy? politicaBase, StorageProcessingPolicy? politicaGabinete,
        OfficeProfileConfig? perfil, OfficeEngineConfig? motor);
}

/// <summary>Aplica reglas comunes y conserva separadas las huellas OCR históricas y Office.</summary>
public sealed class StorageProcessingPolicyResolver : IStorageProcessingPolicyResolver
{
    /// <summary>Resuelve OCR con la misma huella y combinación de límites que las intenciones existentes.</summary>
    /// <param name="basePolicy">Política base del ámbito.</param>
    /// <param name="cabinetPolicy">Override de gabinete.</param>
    /// <param name="profile">Perfil OCR acreditado por configuración.</param>
    /// <param name="engine">Motor OCR referenciado por el perfil.</param>
    /// <returns>Estado de política deshabilitada o configuración OCR efectiva; no acepta perfil nulo cuando está habilitada.</returns>
    /// <remarks>Resolve implementa el contrato público compatible; excepción LEG-07.</remarks>
    public StorageProcessingEffectivePolicy Resolve(StorageProcessingPolicy? basePolicy, StorageProcessingPolicy? cabinetPolicy, OcrProfileConfig? profile, OcrEngineConfig? engine)
    {
        var estado = ResolverHerenciaPolitica(basePolicy, cabinetPolicy);
        if (!estado.Enabled) return estado;
        if (profile is null || engine is null || !profile.IsActive || !engine.IsActive
            || profile.ProfileKey != estado.ProfileKey || profile.EngineConfigId != engine.Id)
            throw new StorageProcessingException("STORAGE_PROCESSING_PROFILE_INVALID");
        var bytes = Min(estado.MaxBytes, profile.MaxFileBytes);
        var paginas = Min(estado.MaxPages, profile.MaxPages);
        if (bytes == 0 || paginas <= 0) throw new StorageProcessingException("STORAGE_PROCESSING_LIMIT_INVALID");
        return estado with { MaxBytes = bytes, MaxPages = paginas,
            ProfileVersion = StorageProcessingCanonicalIdentity.ProfileVersion(profile, engine, bytes, paginas) };
    }

    /// <summary>Resuelve Office con el perfil explícito, motor activo y versión independiente de OCR.</summary>
    /// <param name="politicaBase">Política base del ámbito.</param>
    /// <param name="politicaGabinete">Override del gabinete.</param>
    /// <param name="perfil">Perfil Office que habilita extracción de texto.</param>
    /// <param name="motor">Motor activo del perfil con capacidad positiva.</param>
    /// <returns>Política Office efectiva o rechazo controlado; los límites de conversión siguen perteneciendo al worker.</returns>
    public StorageProcessingEffectivePolicy ResolverPoliticaOffice(StorageProcessingPolicy? politicaBase, StorageProcessingPolicy? politicaGabinete,
        OfficeProfileConfig? perfil, OfficeEngineConfig? motor)
    {
        var estado = ResolverHerenciaPolitica(politicaBase, politicaGabinete);
        if (!estado.Enabled) return estado;
        if (perfil is null || motor is null || !perfil.IsActive || !motor.IsActive || !perfil.EnableTextExtraction
            || perfil.ProfileKey != estado.ProfileKey || perfil.EngineConfigId != motor.Id || perfil.MaxChars <= 0 || motor.MaxParallelJobs <= 0)
            throw new StorageProcessingException("STORAGE_PROCESSING_PROFILE_INVALID");
        return estado with { ProcessorType = "OFFICE",
            ProfileVersion = StorageProcessingCanonicalIdentity.CalcularVersionPerfilOffice(perfil, motor, estado.MaxBytes, estado.MaxPages) };
    }

    /// <summary>Contrasta formas, ámbito, herencia y límites antes de consultar la configuración específica.</summary>
    /// <param name="politicaBase">Política base válida solo con gabinete vacío.</param>
    /// <param name="politicaGabinete">Política de gabinete con modo inherit/enabled/disabled.</param>
    /// <returns>Estado común sin huella ni discriminador de procesador.</returns>
    private static StorageProcessingEffectivePolicy ResolverHerenciaPolitica(StorageProcessingPolicy? politicaBase, StorageProcessingPolicy? politicaGabinete)
    {
        if (politicaBase is not null && (politicaBase.Cabinet != "" || politicaBase.Mode is not ("enabled" or "disabled")))
            throw new StorageProcessingException("STORAGE_PROCESSING_BASE_POLICY_INVALID");
        if (politicaGabinete is not null && (string.IsNullOrWhiteSpace(politicaGabinete.Cabinet) || politicaGabinete.Mode is not ("inherit" or "enabled" or "disabled")))
            throw new StorageProcessingException("STORAGE_PROCESSING_CABINET_POLICY_INVALID");
        if (politicaBase is not null && politicaGabinete is not null && politicaBase.ScopeKey != politicaGabinete.ScopeKey)
            throw new StorageProcessingException("STORAGE_PROCESSING_POLICY_SCOPE_MISMATCH");
        var modo = politicaGabinete?.Mode ?? "inherit";
        var bytes = Min(politicaBase?.MaxBytes, politicaGabinete?.MaxBytes);
        var paginas = Min(politicaBase?.MaxPages, politicaGabinete?.MaxPages);
        if (bytes == 0 || paginas <= 0) throw new StorageProcessingException("STORAGE_PROCESSING_LIMIT_INVALID");
        return new(modo == "enabled" || modo == "inherit" && politicaBase?.Mode == "enabled",
            politicaBase?.Paused == true || politicaGabinete?.Paused == true, politicaGabinete?.ProfileKey ?? politicaBase?.ProfileKey,
            null, bytes, paginas, politicaBase?.Revision ?? 0, politicaGabinete?.Revision ?? 0);
    }

    private static T? Min<T>(T? a, T? b) where T : struct, IComparable<T> =>
        !a.HasValue ? b : !b.HasValue ? a : a.Value.CompareTo(b.Value) <= 0 ? a : b;
    public static bool ShouldPausePending(string state, StorageProcessingEffectivePolicy policy) =>
        state is "ready" or "paused" && !policy.CanDispatch;
}
