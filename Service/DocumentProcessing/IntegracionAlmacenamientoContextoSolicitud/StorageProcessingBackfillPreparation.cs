using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using System.Text.Json;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingBackfillPreparation
{
    Task<StorageProcessingBackfillItem> PrepareAsync(StorageProcessingScope scope, StorageProcessingBackfill operation, long documentId, CancellationToken token = default);
}

/// <summary>Prepara un documento del backfill con manifest completo y política del procesador, conservando resultados vigentes.</summary>
/// <param name="identities">Identidad común del documento solicitado.</param>
/// <param name="locations">Ubicación legacy de disco/carpeta acreditada en la tabla documental.</param>
/// <param name="routes">Ruta canónica configurada del gabinete.</param>
/// <param name="folders">Reglas existentes de carpeta de almacenamiento.</param>
/// <param name="paths">Protección de rutas y límites del raíz.</param>
/// <param name="naming">Convenciones vigentes de archivos DIG y XML.</param>
/// <param name="policies">Política base y override del gabinete.</param>
/// <param name="policyResolver">Herencia y huella de perfil OCR u Office.</param>
/// <param name="configurations">Catálogo OCR para formatos de ese procesador.</param>
/// <param name="intents">Intenciones existentes para deduplicar preparación.</param>
/// <param name="dispatches">Referencias de archivos y trabajos del núcleo.</param>
/// <param name="results">Disponibilidad de los resultados compartidos.</param>
/// <param name="configuracionesOffice">Catálogo Office real inyectado por DI.</param>
public sealed class StorageProcessingBackfillPreparation(IStorageProcessingIdentityResolver identities,
    IReemplazoPdfDocumentLocationRepository locations, IStorageRouteRepository routes, IStorageFolderLegacyPolicy folders,
    IStoragePathResolver paths, IStorageNamingService naming, IStorageProcessingPolicyRepository policies, IStorageProcessingPolicyResolver policyResolver,
    IOcrConfigurationRepository configurations, IStorageProcessingIntentRepository intents,
    IStorageProcessingDispatchRepository dispatches, IStorageProcessingResultService results,
    IOfficeConfigurationRepository? configuracionesOffice = null) : IStorageProcessingBackfillPreparation
{
    /// <summary>Inspecciona el conjunto original y selecciona el perfil de su formato antes de admitir extracción asíncrona.</summary>
    /// <param name="scope">Ámbito autorizado del backfill.</param>
    /// <param name="operation">Operación durable que limita gabinete, rango y lote.</param>
    /// <param name="documentId">Documento concreto existente a preparar.</param>
    /// <param name="token">Cancelación de descripción y consultas.</param>
    /// <returns>Admisión nueva, reutilización o causa segura; no ejecuta OCR/conversión ni fabrica archivos.</returns>
    /// <remarks>PrepareAsync implementa IStorageProcessingBackfillPreparation y conserva su contrato público; excepción LEG-07.</remarks>
    public async Task<StorageProcessingBackfillItem> PrepareAsync(StorageProcessingScope scope, StorageProcessingBackfill operation, long documentId, CancellationToken token = default)
    {
        var identity = await identities.ResolveAsync(scope.Alias, operation.Cabinet, documentId, token);
        var location = await locations.GetLocationByIdAsync(identity.Cabinet, documentId, scope.Alias)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_DELETED");
        var route = await routes.GetRouteAsync(identity.Cabinet, scope.Alias)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_ROUTE_REQUIRED");
        var folder = folders.ResolveFolder(route.RutaAlmacenamiento, identity.Cabinet, location.Disco, location.Carpeta);
        var relative = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal).Replace('\\','/');
        var directory = paths.ResolveSafePath(route.RutaAlmacenamiento, relative);
        var names = naming.Generate(documentId,"pdf"); // The extension does not affect either stem or XML name.
        var stem = Path.GetFileNameWithoutExtension(names.NombreArchivoPrincipal);
        StorageProcessingFileSourceResolver.RequireNoReparse(route.RutaAlmacenamiento, Path.Combine(directory, "probe"), true);
        var entries = Directory.EnumerateFiles(directory, stem + ".*").ToArray();
        var xml = Directory.EnumerateFiles(directory,Path.GetFileNameWithoutExtension(names.NombreXml)+".*")
            .Where(p=>string.Equals(Path.GetFileName(p),names.NombreXml,StringComparison.OrdinalIgnoreCase)).ToArray();
        if (xml.Length != 1 || entries.Any(p => p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)))
            throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_INCOMPLETE");
        var content = entries.Where(p => !string.Equals(Path.GetExtension(p), ".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => StorageProcessingPhysicalManifest.EsArchivoAcompananteNumerado(p) ? 1 : 0).ThenBy(Path.GetFileName, StringComparer.Ordinal).ToArray();
        if (content.Length == 0) throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_INCOMPLETE");
        var extension = Path.GetExtension(content[0]).TrimStart('.').ToLowerInvariant();
        if (DocumentProcessingService.SelectProcessor(extension) == DocumentProcessingProcessors.Unsupported)
            return new(documentId, null, ErrorCode: "STORAGE_PROCESSING_FORMAT_UNSUPPORTED");
        var basis = await policies.GetAsync(scope, "", token); var cabinet = await policies.GetAsync(scope, identity.Cabinet, token);
        var enabled = cabinet?.Mode == "enabled" || (cabinet?.Mode ?? "inherit") == "inherit" && basis?.Mode == "enabled";
        if (!enabled || basis?.Paused == true || cabinet?.Paused == true) throw new StorageProcessingException("STORAGE_PROCESSING_BACKFILL_PAUSED");
        var effective = await SeleccionPerfilProcesamientoAlmacenamiento.ResolverPoliticaPorFormatoAsync(
            scope, extension, basis, cabinet, configurations, configuracionesOffice, policyResolver, token);
        var described = new List<StorageProcessingFile>();
        for (var i=0;i<content.Length;i++) {
            token.ThrowIfCancellationRequested();
            StorageProcessingFileSourceResolver.RequireNoReparse(route.RutaAlmacenamiento, content[i]);
            described.Add(await StorageProcessingAdmissionService.Describe(i,Path.GetFileName(content[i]),content[i],token));
        }
        var snapshot = new StorageProcessingAdmissionSnapshot(2,effective,relative,Path.GetFileName(xml[0]),described);
        var verified = await StorageProcessingPhysicalManifest.VerifyAsync(snapshot,route.RutaAlmacenamiento,paths,token);
        var latest = await intents.LatestAsync(identity,token);
        if (latest is not null && latest.ContentVersion == verified.Content.Digest && latest.ProfileVersion == effective.ProfileVersion) {
            if (latest.Status is "ready" or "paused" or "dispatched") return new(documentId,null,Skip:true);
            if (latest.Status == "completed") {
                var claim = new StorageProcessingClaim(identity,latest,effective,"backfill-inspection",latest.Revision,0,1);
                var cursor=0L; var allReady=true; var total=0;
                while(true) {
                    var page=await dispatches.FilePageAsync(identity,latest.Id,cursor,100,token);
                    if(page.Count==0)break;
                    foreach(var file in page) { total++; if((await results.InspectFileAsync(claim,file,false,token)).Availability!="ready")allReady=false; }
                    cursor=page[^1].Id;
                }
                if(allReady && total>0)return new(documentId,null,Skip:true);
            }
            // Explicit retry of the same failed extraction belongs to its retry
            // operation; a historical sweep must not clone its canonical jobs.
            return new(documentId,null,ErrorCode:"STORAGE_PROCESSING_EXISTING_EXTRACTION_UNAVAILABLE");
        }
        var admission = new StorageProcessingAdmission {
            Identity=identity,Snapshot=snapshot,
            StorageOperationId="backfill:"+operation.OperationKey+":"+StorageProcessingCanonicalIdentity.Number(documentId)
        };
        return new(documentId,admission);
    }
}
