using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Core;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Selecciona el catálogo por formato sin sustituir la clave administrativa ni recurrir a configuración de respaldo.</summary>
public static class SeleccionPerfilProcesamientoAlmacenamiento
{
    /// <summary>Resuelve el perfil explícito del procesador correspondiente y conserva la validación OCR histórica.</summary>
    /// <param name="ambito">Alias y ámbito acreditados por el servidor.</param>
    /// <param name="extension">Extensión del archivo original, con o sin punto.</param>
    /// <param name="politicaBase">Política base persistida o null.</param>
    /// <param name="politicaGabinete">Override del gabinete o null.</param>
    /// <param name="perfilesOcr">Catálogo OCR existente para PDF e imágenes.</param>
    /// <param name="perfilesOffice">Catálogo Office; su ausencia impide admitir formatos Office.</param>
    /// <param name="politicas">Validación común de herencia, límites y huella del perfil seleccionado.</param>
    /// <param name="cancelacion">Cancelación antes y después de los catálogos legacy.</param>
    /// <returns>Política efectiva con perfil/motor compatibles o rechazo controlado; no crea jobs ni ejecuta extractores.</returns>
    public static async Task<StorageProcessingEffectivePolicy> ResolverPoliticaPorFormatoAsync(
        StorageProcessingScope ambito, string extension, StorageProcessingPolicy? politicaBase,
        StorageProcessingPolicy? politicaGabinete, IOcrConfigurationRepository perfilesOcr,
        IOfficeConfigurationRepository? perfilesOffice, IStorageProcessingPolicyResolver politicas,
        CancellationToken cancelacion = default)
    {
        cancelacion.ThrowIfCancellationRequested();
        var habilitada = politicaGabinete?.Mode == "enabled"
            || (politicaGabinete?.Mode ?? "inherit") == "inherit" && politicaBase?.Mode == "enabled";
        if (!habilitada) return politicas.Resolve(politicaBase, politicaGabinete, null, null);
        var clave = politicaGabinete?.ProfileKey ?? politicaBase?.ProfileKey;
        var formato = extension.Trim().TrimStart('.').ToLowerInvariant();
        if (DocumentProcessingService.SelectProcessor(formato) == "OFFICE")
        {
            if (perfilesOffice is null || string.IsNullOrWhiteSpace(clave))
                throw new StorageProcessingException("STORAGE_PROCESSING_PROFILE_INVALID");
            var perfil = await perfilesOffice.GetActiveProfileAsync(ambito.Alias, formato, clave);
            cancelacion.ThrowIfCancellationRequested();
            var motor = perfil is null ? null : await perfilesOffice.GetActiveEngineAsync(ambito.Alias, perfil.EngineConfigId);
            cancelacion.ThrowIfCancellationRequested();
            if (formato is "doc" or "rtf" or "xls" or "ppt" && perfil?.EnableLegacyConversion != true)
                throw new StorageProcessingException("STORAGE_PROCESSING_PROFILE_INVALID");
            return politicas.ResolverPoliticaOffice(politicaBase, politicaGabinete, perfil, motor);
        }
        var perfilOcr = await perfilesOcr.GetActiveProfileAsync(ambito.Alias,
            OcrDocumentProcessorAdapter.ResolveOcrSourceKind(formato), formato, clave);
        cancelacion.ThrowIfCancellationRequested();
        var motorOcr = perfilOcr is null ? null : await perfilesOcr.GetActiveEngineAsync(ambito.Alias, perfilOcr.EngineConfigId);
        cancelacion.ThrowIfCancellationRequested();
        return politicas.Resolve(politicaBase, politicaGabinete, perfilOcr, motorOcr);
    }
}
