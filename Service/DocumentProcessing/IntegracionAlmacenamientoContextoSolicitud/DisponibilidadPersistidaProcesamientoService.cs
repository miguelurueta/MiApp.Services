using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Referencia común ya persistida, sin texto, bytes o ubicación física.</summary>
/// <param name="Id">Referencia canónica del fragmento emitida por el núcleo.</param>
/// <param name="Archivo">Identificador persistido de archivo del manifiesto.</param>
/// <param name="Pagina">Página conocida o null.</param>
/// <param name="Orden">Orden determinista dentro de la respuesta acotada.</param>
public sealed record ReferenciaFragmentoComun(string Id, string Archivo, int? Pagina, int Orden);

/// <summary>Disponibilidad del último conjunto confirmado en datos; la lectura posterior debe revalidar permisos y artefactos.</summary>
/// <param name="Estado">Estado documental exclusivo.</param>
/// <param name="Motivo">Motivo controlado sin causa cruda.</param>
/// <param name="Version">ContentVersion común o null.</param>
/// <param name="Extraccion">DedupeKey común que identifica conjunto, perfil y extractor, o null.</param>
/// <param name="Fragmentos">Referencias comunes, nunca texto.</param>
/// <param name="PuedePreparar">True únicamente ante ausencia/obsolescencia y política habilitada.</param>
/// <param name="Sello">Sello de comparación de intención, referencias y decisión de política, sin hashes de archivos nuevos.</param>
public sealed record DisponibilidadPersistidaDocumento(string Estado, string? Motivo, string? Version, string? Extraccion,
    IReadOnlyList<ReferenciaFragmentoComun> Fragmentos, bool PuedePreparar, string Sello);

/// <summary>Consulta metadata común sin lectores físicos, preparación ni lectura de texto.</summary>
public interface IDisponibilidadPersistidaProcesamientoService
{
    /// <summary>Reúne estado y referencias del último conjunto confirmado, dentro del presupuesto.</summary>
    /// <param name="identidad">Documento cuyo permiso ya acreditó el consumidor.</param>
    /// <param name="limiteFragmentos">Máximo de referencias entre uno y 2000.</param>
    /// <param name="cancelacion">Cancelación de todas las etapas.</param>
    /// <returns>Disponibilidad persistida; no certifica por sí sola existencia física actual del artefacto.</returns>
    Task<DisponibilidadPersistidaDocumento> ConsultarDisponibilidadPersistidaAsync(StorageProcessingIdentity identidad,
        int limiteFragmentos, CancellationToken cancelacion = default);
}

/// <summary>Reutiliza intención, políticas, manifiesto, jobs y referencias comunes; nunca abre archivos ni crea jobs.</summary>
/// <param name="intenciones">Lectura de intención y existencia.</param>
/// <param name="politicas">Decisión persistida por ámbito/gabinete.</param>
/// <param name="despachos">Archivos y despachos comunes.</param>
/// <param name="trabajos">Jobs y descriptores reflejados existentes.</param>
/// <param name="referencias">Lectura de referencias con texto excluido de SQL.</param>
/// <param name="opciones">Ámbitos acreditados y gate de preparación; no bloquea reutilización de resultados.</param>
/// <param name="preparaciones">Consulta de demandas durables para distinguir pausa/fallo de ausencia y evitar pendientes indefinidos.</param>
public sealed class DisponibilidadPersistidaProcesamientoService(IStorageProcessingIntentRepository intenciones,
    IStorageProcessingPolicyRepository politicas, IStorageProcessingDispatchRepository despachos,
    IDocumentProcessingRepository trabajos, IStorageProcessingTextQueryRepository referencias,
    IOptions<StorageProcessingOptions> opciones, IPreparacionDocumentoProcesamientoRepository preparaciones) : IDisponibilidadPersistidaProcesamientoService
{
    /// <summary>Comprueba pertenencia y último conjunto, calcula cobertura multiarchivo y conserva causas de consultas fallidas.</summary>
    /// <param name="identidad">Identidad canónica previamente autorizada.</param>
    /// <param name="limiteFragmentos">Presupuesto de referencias, sin truncamiento declarado completo.</param>
    /// <param name="cancelacion">Cancelación propagada incluso a APIs legacy mediante comprobaciones posteriores.</param>
    /// <returns>Resultado común acotado; una carrera de intención produce conflicto controlado, nunca una versión vieja aceptada silenciosamente.</returns>
    public async Task<DisponibilidadPersistidaDocumento> ConsultarDisponibilidadPersistidaAsync(StorageProcessingIdentity identidad,
        int limiteFragmentos, CancellationToken cancelacion = default)
    {
        cancelacion.ThrowIfCancellationRequested();
        if (limiteFragmentos is < 1 or > 2000) throw new StorageProcessingException("STORAGE_PROCESSING_REFERENCE_BUDGET");
        var clave = StorageProcessingCanonicalIdentity.Document(identidad).Digest;
        var general = await politicas.GetAsync(identidad.Scope, "", cancelacion);
        var gabinete = await politicas.GetAsync(identidad.Scope, identidad.Cabinet, cancelacion);
        var habilitada = opciones.Value.Enabled && (gabinete?.Mode == "enabled" || (gabinete?.Mode ?? "inherit") == "inherit" && general?.Mode == "enabled");
        var pausada = general?.Paused == true || gabinete?.Paused == true;
        var intencion = await intenciones.LatestAsync(identidad, cancelacion);
        var selloBase = StorageProcessingCanonicalIdentity.Encode("storage-index-observation-v1", clave,
            intencion?.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), intencion?.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            intencion?.ContentVersion, intencion?.DedupeKey, general?.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            gabinete?.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), habilitada.ToString(), pausada.ToString()).Digest;
        if (!await intenciones.DocumentExistsAsync(identidad, cancelacion))
            return new("stale", "document_deleted", null, null, [], false, selloBase);
        if (intencion is null || intencion.Status is "obsolete" or "cancelled")
        {
            var demanda = await preparaciones.ConsultarPreparacionDocumentoAsync(identidad, selloBase, cancelacion);
            var reciente = await intenciones.LatestAsync(identidad, cancelacion);
            if (reciente?.Id != intencion?.Id || reciente?.Revision != intencion?.Revision)
                throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
            if (demanda is not null)
            {
                var estadoDemanda = demanda.Status is "completed" or "failed" ? "failed"
                    : !habilitada || pausada || demanda.Status == "paused" ? "paused"
                    : demanda.Status == "running" ? "processing" : demanda.Status == "accepted" ? "pending" : "failed";
                var selloDemanda = StorageProcessingCanonicalIdentity.Encode("storage-index-demand-observation-v1", selloBase,
                    demanda.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), demanda.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture), demanda.Status).Digest;
                return new(estadoDemanda, estadoDemanda == "failed" ? "preparation_without_current_intent"
                    : estadoDemanda == "paused" ? "operational_pause" : "durable_preparation_requested", null, null, [], false, selloDemanda);
            }
            return new(habilitada ? pausada ? "paused" : "pending" : "excluded",
                !habilitada ? "policy_disabled" : pausada ? "operational_pause" : "preparation_required", null, null, [], habilitada && !pausada, selloBase);
        }
        if (intencion.ScopeKey != identidad.Scope.ScopeKey || intencion.Cabinet != identidad.Cabinet || intencion.DocumentId != identidad.DocumentId)
            throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_CONFLICT");
        if (intencion.ManifestId is null || intencion.ContentVersion is null || intencion.Status == "waiting_physical_confirmation")
            return new(!habilitada || pausada ? "paused" : "pending", "physical_confirmation_pending", null, null, [], false, selloBase);
        var archivos = await despachos.FilePageAsync(identidad, intencion.Id, 0, 201, cancelacion);
        if (archivos.Count > 200) throw new StorageProcessingException("STORAGE_PROCESSING_FILE_BUDGET");
        var estados = new List<string>();
        var fragmentos = new List<ReferenciaFragmentoComun>();
        foreach (var archivo in archivos)
        {
            if (archivo.ManifestId != intencion.ManifestId) throw new StorageProcessingException("STORAGE_PROCESSING_MANIFEST_MISMATCH");
            var despacho = await despachos.GetAsync(identidad, intencion.Id, archivo.Id, cancelacion);
            if (despacho?.DocprocJobId is null) { estados.Add("pending"); continue; }
            var trabajo = await trabajos.GetJobAsync(despacho.DocprocJobId.Value, identidad.Scope.Alias);
            cancelacion.ThrowIfCancellationRequested();
            if (trabajo is null) { estados.Add("failed"); continue; }
            var mismoAmbito = string.Equals(trabajo.StoredAlias, identidad.Scope.Alias, StringComparison.OrdinalIgnoreCase)
                || trabajo.StoredAlias is not null && opciones.Value.BaseScopes.TryGetValue(trabajo.StoredAlias, out var ambito)
                    && ambito == identidad.Scope.ScopeKey;
            if (!mismoAmbito || trabajo.StoredGabinete != identidad.Cabinet || trabajo.StoredIdDocumento != identidad.DocumentId
                || trabajo.InputFileHash != archivo.FileHash)
                throw new StorageProcessingException("STORAGE_PROCESSING_JOB_IDENTITY_MISMATCH");
            if (trabajo.Status is not ("ready" or "low_quality"))
            {
                estados.Add(trabajo.Status is "queued" or "processing" or "retry_pending" ? "processing" : trabajo.Status == "unsupported" ? "unsupported" : "failed");
                continue;
            }
            var artefactos = await trabajos.ListArtifactsAsync(trabajo.Id, identidad.Scope.Alias);
            cancelacion.ThrowIfCancellationRequested();
            var artefacto = artefactos.Where(a => a.DocprocJobId == trabajo.Id && a.ArtifactType == "plain_text" && a.ProcessorArtifactId.HasValue).ToArray();
            if (artefacto.Length != 1 || intencion.DedupeKey is null) { estados.Add("partial"); continue; }
            var filas = await referencias.ConsultarReferenciasFragmentosAsync(identidad, intencion.Id, archivo.Id,
                artefacto[0].ProcessorArtifactId!.Value, despacho.ProcessorType, limiteFragmentos - fragmentos.Count + 1, cancelacion);
            if (fragmentos.Count + filas.Count > limiteFragmentos) throw new StorageProcessingException("STORAGE_PROCESSING_REFERENCE_BUDGET");
            if (filas.Any(f => f.Text.Length != 0 || f.IntentId != intencion.Id || f.ManifestFileId != archivo.Id || f.DocprocJobId != trabajo.Id))
                throw new StorageProcessingException("STORAGE_PROCESSING_REFERENCE_MISMATCH");
            foreach (var fila in filas)
                fragmentos.Add(new(fila.ReferenceKey, StorageProcessingCanonicalIdentity.Number(fila.ManifestFileId), fila.PageNumber, fragmentos.Count));
            estados.Add(filas.Count > 0 && trabajo.Status == "ready" ? "ready" : "partial");
        }
        var ultima = await intenciones.LatestAsync(identidad, cancelacion);
        if (ultima?.Id != intencion.Id || ultima.Revision != intencion.Revision || ultima.ContentVersion != intencion.ContentVersion)
            throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
        var estado = estados.Count == 0 ? "failed" : estados.All(e => e == "ready") ? "ready"
            : fragmentos.Count > 0 || estados.Contains("partial") ? "partial"
            : estados.Contains("processing") ? "processing" : estados.Contains("pending") ? "pending"
            : estados.All(e => e == "unsupported") ? "unsupported" : "failed";
        if ((!habilitada || pausada) && estado is "pending" or "processing") estado = "paused";
        var motivo = estado == "paused" ? "operational_pause" : estado == "partial" ? "incomplete_persisted_result" : estado == "failed" ? "extraction_failed" : null;
        var sello = StorageProcessingCanonicalIdentity.Encode("storage-index-references-v1", selloBase,
            estado, string.Join(':', fragmentos.Select(f => f.Id))).Digest;
        return new(estado, motivo, intencion.ContentVersion, intencion.DedupeKey, fragmentos, false, sello);
    }
}
