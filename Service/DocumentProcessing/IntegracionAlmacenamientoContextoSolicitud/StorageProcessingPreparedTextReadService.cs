using System.Globalization;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Lee fragmentos comunes ya persistidos con autorización actual, sin acceso físico ni preparación.</summary>
public interface IStorageProcessingPreparedTextReadService
{
    /// <summary>Acredita versión, extracción y pertenencia de las referencias y revalida antes de entregar texto.</summary>
    /// <param name="identidad">Identidad canónica resuelta por el servidor dentro del ámbito del actor.</param>
    /// <param name="usuarioDocumental">Identificador DocuArchi obtenido del principal autenticado, nunca del body público.</param>
    /// <param name="versionOrigen">Versión común que conserva la asociación preparada.</param>
    /// <param name="referenciaExtraccion">Extracción común que debe seguir siendo la vigente.</param>
    /// <param name="referencias">Identificadores comunes únicos, ordenados y acotados a 2000.</param>
    /// <param name="cancelacion">Cancelación propagada a todas las consultas.</param>
    /// <returns>Fragmentos exactos en el orden solicitado; cualquier carrera rechaza la entrega completa.</returns>
    Task<IReadOnlyList<StorageProcessingQueryChunk>> LeerFragmentosPreparadosAsync(StorageProcessingIdentity identidad,
        long usuarioDocumental, string versionOrigen, string referenciaExtraccion, IReadOnlyList<string> referencias,
        CancellationToken cancelacion = default);
}

/// <summary>Reutiliza las tablas y consultas OCR/Office existentes; no depende de verificadores físicos, parsers o jobs productores.</summary>
/// <param name="disponibilidad">Estado y referencias comunes calculados exclusivamente desde persistencia.</param>
/// <param name="intenciones">Última intención del documento y su versión confirmada.</param>
/// <param name="despachos">Pertenencia de cada archivo al conjunto y su job común.</param>
/// <param name="trabajos">Descriptores comunes de artefactos ya producidos.</param>
/// <param name="consultas">Consultas Dapper existentes para fragmentos OCR y Office.</param>
/// <param name="autorizacion">Permiso actual de gabinete y existencia del documento.</param>
public sealed class StorageProcessingPreparedTextReadService(IDisponibilidadPersistidaProcesamientoService disponibilidad,
    IStorageProcessingIntentRepository intenciones, IStorageProcessingDispatchRepository despachos,
    IDocumentProcessingRepository trabajos, IStorageProcessingTextQueryRepository consultas,
    IStorageProcessingReadAuthorizationRepository autorizacion) : IStorageProcessingPreparedTextReadService
{
    /// <summary>Lee solo conjuntos confirmados y rechaza referencias ajenas, artefactos rotos, versiones cambiadas o permisos revocados.</summary>
    /// <param name="identidad">Identidad documental del servidor, autorizada además por el módulo consumidor.</param>
    /// <param name="usuarioDocumental">Actor DocuArchi autenticado.</param>
    /// <param name="versionOrigen">Versión que espera el consumidor.</param>
    /// <param name="referenciaExtraccion">Resultado compartido que espera el consumidor.</param>
    /// <param name="referencias">Referencias comunes en el orden de salida, sin generar otros IDs.</param>
    /// <param name="cancelacion">Cancelación antes y después de operaciones que no aceptan token.</param>
    /// <returns>Texto y procedencia de las referencias acreditadas; no entrega resultados parciales ante carreras.</returns>
    public async Task<IReadOnlyList<StorageProcessingQueryChunk>> LeerFragmentosPreparadosAsync(StorageProcessingIdentity identidad,
        long usuarioDocumental, string versionOrigen, string referenciaExtraccion, IReadOnlyList<string> referencias,
        CancellationToken cancelacion = default)
    {
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            if (referencias.Count is < 1 or > 2000 || referencias.Any(string.IsNullOrWhiteSpace)
                || referencias.Distinct(StringComparer.Ordinal).Count() != referencias.Count)
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
            await ValidarPermisoLecturaPreparadaAsync(identidad, usuarioDocumental, cancelacion);
            var anterior = await disponibilidad.ConsultarDisponibilidadPersistidaAsync(identidad, 2000, cancelacion);
            if (anterior.Version != versionOrigen || anterior.Extraccion != referenciaExtraccion || anterior.Estado is not ("ready" or "partial"))
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_STALE");
            if (anterior.Fragmentos.Select(f => f.Id).Distinct(StringComparer.Ordinal).Count() != anterior.Fragmentos.Count)
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
            var esperadas = anterior.Fragmentos.ToDictionary(f => f.Id, StringComparer.Ordinal);
            if (referencias.Any(id => !esperadas.ContainsKey(id)))
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
            var intencion = await intenciones.LatestAsync(identidad, cancelacion);
            if (intencion?.ManifestId is null || intencion.ContentVersion != versionOrigen || intencion.DedupeKey != referenciaExtraccion
                || intencion.Status is "obsolete" or "cancelled" or "waiting_physical_confirmation")
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_STALE");
            var encontrados = new Dictionary<string, StorageProcessingQueryChunk>(StringComparer.Ordinal);
            foreach (var grupo in referencias.Select(id => esperadas[id]).GroupBy(f => f.Archivo, StringComparer.Ordinal))
            {
                if (!long.TryParse(grupo.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var archivo) || archivo <= 0)
                    throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
                var despacho = await despachos.GetAsync(identidad, intencion.Id, archivo, cancelacion);
                if (despacho?.DocprocJobId is not > 0)
                    throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_ARTIFACT_MISSING");
                var artefactos = await trabajos.ListArtifactsAsync(despacho.DocprocJobId.Value, identidad.Scope.Alias);
                cancelacion.ThrowIfCancellationRequested();
                var acreditados = artefactos.Where(a => a.DocprocJobId == despacho.DocprocJobId
                    && a.ArtifactType == "plain_text" && a.ProcessorArtifactId.HasValue).ToArray();
                if (acreditados.Length != 1)
                    throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_ARTIFACT_MISSING");
                var esperadasArchivo = anterior.Fragmentos.Where(f => f.Archivo == grupo.Key).ToDictionary(f => f.Id, StringComparer.Ordinal);
                var filas = await consultas.ConsultarFragmentosAsync(identidad, intencion.Id, archivo,
                    acreditados[0].ProcessorArtifactId!.Value, despacho.ProcessorType, null, esperadasArchivo.Count + 1, cancelacion);
                if (filas.Count != esperadasArchivo.Count || filas.Select(f => f.ReferenceKey).Distinct(StringComparer.Ordinal).Count() != filas.Count
                    || filas.Any(f => f.IntentId != intencion.Id || f.ManifestFileId != archivo || f.DocprocJobId != despacho.DocprocJobId
                        || f.ArtifactId != acreditados[0].ProcessorArtifactId || f.Text is null || f.PageNumber <= 0
                        || !esperadasArchivo.TryGetValue(f.ReferenceKey, out var esperada) || esperada.Pagina != f.PageNumber))
                    throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
                var seleccionadas = grupo.Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
                foreach (var fila in filas.Where(f => seleccionadas.Contains(f.ReferenceKey))) encontrados.Add(fila.ReferenceKey, fila);
            }
            var vigente = await disponibilidad.ConsultarDisponibilidadPersistidaAsync(identidad, 2000, cancelacion);
            if (vigente.Sello != anterior.Sello || vigente.Version != versionOrigen || vigente.Extraccion != referenciaExtraccion)
                throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
            await ValidarPermisoLecturaPreparadaAsync(identidad, usuarioDocumental, cancelacion);
            cancelacion.ThrowIfCancellationRequested();
            if (encontrados.Count != referencias.Count)
                throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_ARTIFACT_MISSING");
            return referencias.Select(id => encontrados[id]).ToArray();
        }
        catch (OperationCanceledException) { throw; }
        catch (StorageProcessingException) { throw; }
        catch (Exception causa) { throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_READ_FAILED", causa); }
    }

    /// <summary>Revalida el permiso vigente sin usar la política OCR como concesión de acceso.</summary>
    /// <param name="identidad">Gabinete y documento canónicos acreditados por el consumidor.</param>
    /// <param name="usuarioDocumental">Actor positivo obtenido del principal autenticado.</param>
    /// <param name="cancelacion">Cancelación de las comprobaciones.</param>
    /// <returns>Tarea completada únicamente cuando el permiso y documento siguen vigentes.</returns>
    private async Task ValidarPermisoLecturaPreparadaAsync(StorageProcessingIdentity identidad, long usuarioDocumental, CancellationToken cancelacion)
    {
        if (usuarioDocumental <= 0 || !await autorizacion.PuedeLeerDocumentoAsync(usuarioDocumental, identidad.Cabinet,
            identidad.DocumentId, identidad.Scope.Alias, cancelacion))
            throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
    }
}
