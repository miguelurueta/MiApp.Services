using System.Diagnostics;
using System.Globalization;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.Workflow.BandejaCorrespondencia;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.Indexing;

/// <summary>Prepara una instantánea acotada fuera de HTTP; el invocador de fondo conserva el evento para reintentar.</summary>
public interface ISolicitudDocumentalContextIndexingService
{
    /// <summary>Autoriza, lista y reconcilia asociaciones sin abrir archivos ni ejecutar extracción.</summary>
    /// <param name="entrada">Referencias del caso; ID_RESPUESTA_RADICADO es opcional.</param>
    /// <param name="actor">Principal del servidor, reconstituido por el invocador autorizado.</param>
    /// <param name="eventoOrigen">Evento estable del trabajo; repetirlo no vuelve a aplicar la proyección.</param>
    /// <param name="requestId">Correlación segura de la ejecución.</param>
    /// <param name="cancelacion">Cancelación del proceso.</param>
    /// <returns>Contexto confirmado con estados exclusivos y checkpoint, o rechazo sin inventario vacío supuesto.</returns>
    Task<SolicitudContextoFila> IndexarContextoSolicitudAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string eventoOrigen, string requestId, CancellationToken cancelacion = default);
    /// <summary>Revalida un contexto admitido y exige que el lease siga vigente al confirmar el ciclo.</summary>
    /// <param name="entrada">Referencias recuperadas del seguimiento.</param>
    /// <param name="actor">Principal reconstruido desde las cuentas actuales.</param>
    /// <param name="eventoOrigen">Identidad idempotente del ciclo.</param>
    /// <param name="requestId">Correlación segura del worker.</param>
    /// <param name="reserva">Propietario, evento y ciclo que deben conservar la reserva.</param>
    /// <param name="cancelacion">Cancelación del proceso.</param>
    /// <returns>Contexto confirmado con checkpoint y próximo seguimiento, o rechazo sin restaurar referencias antiguas.</returns>
    Task<SolicitudContextoFila> ReconciliarContextoSolicitudAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string eventoOrigen, string requestId, SolicitudLeaseIndexacion reserva, CancellationToken cancelacion = default);
}

/// <summary>Reutiliza la autorización/listado de SCRUM-431 y la transacción de SCRUM-432; la lectura HTTP no lo invoca.</summary>
/// <param name="consultas">Caso de uso existente con inventario interno no serializable.</param>
/// <param name="identidades">Identidad común de base/gabinete/documento.</param>
/// <param name="disponibilidad">Metadata y referencias comunes sin texto ni verificación física nueva.</param>
/// <param name="preparacion">Admisión durable acotada a un documento en el mecanismo común.</param>
/// <param name="indices">Persistencia atómica de asociaciones, cobertura, auditoría y cursor.</param>
/// <param name="eventos">Consulta exacta de eventos y checkpoints propios.</param>
/// <param name="tareas">Referencia candidata de tarea que después autoriza el resolutor existente.</param>
/// <param name="workflow">Identidad/ruta Workflow acreditadas del usuario.</param>
/// <param name="opciones">Mapa de ámbitos del servidor.</param>
/// <param name="logger">Diagnóstico controlado sin contenido, SQL, alias o radicado en texto.</param>
public sealed class SolicitudDocumentalContextIndexingService(ISolicitudDocumentalContextService consultas,
    IStorageProcessingIdentityResolver identidades, IDisponibilidadPersistidaProcesamientoService disponibilidad,
    IPreparacionDocumentoProcesamientoRepository preparacion, ISolicitudDocumentalContextIndexRepository indices,
    ISolicitudDocumentalContextEventRepository eventos, IReferenciaTareaIndexacionRepository tareas,
    IWorkflowInboxContextResolverService workflow, IOptions<StorageProcessingOptions> opciones,
    ILogger<SolicitudDocumentalContextIndexingService> logger) : ISolicitudDocumentalContextIndexingService
{
    /// <summary>Revalida inventario y observaciones antes del commit; sobrepresupuesto, conflicto y cancelación no avanzan el cursor.</summary>
    /// <param name="entrada">Origen y referencias admitidas; la ruta de tarea sola es interna.</param>
    /// <param name="actor">Actor autenticado; la persistencia del índice nunca concede permisos.</param>
    /// <param name="eventoOrigen">Clave opaca estable con máximo de 120 caracteres.</param>
    /// <param name="requestId">Correlación validada y conservada en preparación y logs.</param>
    /// <param name="cancelacion">Cancelación que no se convierte en documento fallido o empty.</param>
    /// <returns>Proyección confirmada o ya procesada; las causas globales se propagan sin publicar su texto.</returns>
    public Task<SolicitudContextoFila> IndexarContextoSolicitudAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string eventoOrigen, string requestId, CancellationToken cancelacion = default) =>
        EjecutarIndexacionSolicitudAsync(entrada, actor, eventoOrigen, requestId, null, cancelacion);

    /// <summary>Repite la consulta autorizada desde un seguimiento durable y confirma únicamente si conserva su lease.</summary>
    /// <param name="entrada">Referencias mínimas recuperadas del contexto admitido.</param>
    /// <param name="actor">Principal reconstruido contra cuentas actuales por el worker.</param>
    /// <param name="eventoOrigen">Identidad estable del ciclo de seguimiento.</param>
    /// <param name="requestId">Correlación segura del ciclo.</param>
    /// <param name="reserva">Propietario y ciclo que deben seguir vigentes al confirmar.</param>
    /// <param name="cancelacion">Cancelación del worker.</param>
    /// <returns>Contexto confirmado junto con el avance durable del seguimiento.</returns>
    public Task<SolicitudContextoFila> ReconciliarContextoSolicitudAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string eventoOrigen, string requestId, SolicitudLeaseIndexacion reserva, CancellationToken cancelacion = default) =>
        EjecutarIndexacionSolicitudAsync(entrada, actor, eventoOrigen, requestId, reserva, cancelacion);

    /// <summary>Autoriza, observa y confirma asociaciones junto con el seguimiento; no abre originales ni ejecuta OCR.</summary>
    /// <param name="entrada">Referencias del origen y respuesta opcional.</param>
    /// <param name="actor">Actor interno acreditado del invocador.</param>
    /// <param name="eventoOrigen">Evento idempotente de admisión o reconciliación.</param>
    /// <param name="requestId">Correlación validada.</param>
    /// <param name="reserva">Lease vigente para reconciliación, o null en admisión inicial.</param>
    /// <param name="cancelacion">Cancelación antes de efectos y confirmación.</param>
    /// <returns>Proyección confirmada, conservando causas globales y rechazo de observaciones obsoletas.</returns>
    private async Task<SolicitudContextoFila> EjecutarIndexacionSolicitudAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string eventoOrigen, string requestId, SolicitudLeaseIndexacion? reserva, CancellationToken cancelacion)
    {
        var reloj = Stopwatch.StartNew();
        cancelacion.ThrowIfCancellationRequested();
        if (actor.Identity?.IsAuthenticated != true) throw new StorageProcessingException("SOL_CTX_UNAUTHORIZED");
        SolicitudContextoReglas.ValidarReferencia(eventoOrigen, 120);
        if (!Regex.IsMatch(requestId ?? "", @"\A[A-Za-z0-9:_-]{1,120}\z")) throw new StorageProcessingException("SOLICITUD_INDEXACION_CORRELACION_INVALIDA");
        if (!int.TryParse(ObtenerClaimIndexacion(actor, "usuarioid"), out var usuarioId) || usuarioId <= 0
            || !long.TryParse(ObtenerClaimIndexacion(actor, "IdUsuarioDa"), out var usuarioDa) || usuarioDa <= 0)
            throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
        if (!int.TryParse(ObtenerClaimIndexacion(actor, "emp"), out var empresa) || empresa <= 0
            || !int.TryParse(ObtenerClaimIndexacion(actor, "mod"), out var modulo) || modulo <= 0)
            throw new StorageProcessingException("SOLICITUD_INDEXACION_ACTOR_INVALIDO");
        var solicitud = await CompletarReferenciaTareaAsync(entrada, actor, usuarioId, cancelacion);
        var inventario = await ConsultarInventarioIndexacionAsync(solicitud, actor, requestId!, cancelacion);
        var alias = ObtenerClaimIndexacion(actor, "defaulalias") ?? throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
        var ambitos = opciones.Value.BaseScopes.Where(p => string.Equals(p.Key, alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (ambitos.Length != 1) throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_MISSING");
        var ambito = new StorageProcessingScope(alias.ToLowerInvariant(), StorageProcessingCanonicalIdentity.Required(ambitos[0].Value, 120));
        if (ambito.ScopeKey != ambito.ScopeKey.Trim()) throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_INVALID");
        // La cobertura depende del permiso actual del actor; no sobrescribe el inventario de otro actor.
        var identidadContexto = StorageProcessingCanonicalIdentity.Encode("solicitud-index-context-v1", inventario.Origen,
            inventario.Gabinete, inventario.Radicado, inventario.Tipo, inventario.IdRutaWorkflow?.ToString(CultureInfo.InvariantCulture),
            inventario.IdTareaWorkflow?.ToString(CultureInfo.InvariantCulture), usuarioDa.ToString(CultureInfo.InvariantCulture),
            inventario.Origen == "GESTION_RESPUESTA" ? inventario.IdRespuestaRadicado?.ToString(CultureInfo.InvariantCulture) : null).Digest;
        var actual = await indices.ConsultarContextoAsync(ambito, identidadContexto, cancelacion);
        var repetido = await eventos.ConsultarEventoOrigenAsync(ambito, identidadContexto, eventoOrigen, cancelacion);
        if (repetido is not null)
        {
            if (reserva is not null) throw new StorageProcessingException("SOLICITUD_INDEXACION_LEASE_PERDIDO");
            return actual?.Contexto ?? throw new StorageProcessingException("SOLICITUD_CONTEXTO_EVENTO_CONFLICTO");
        }
        var documentos = new List<SolicitudDocumentoProyeccion>();
        var observaciones = new List<(StorageProcessingIdentity Identidad, string Sello)>();
        foreach (var idDocumento in inventario.Documentos.Order())
        {
            cancelacion.ThrowIfCancellationRequested();
            var resuelta = await identidades.ResolveAsync(alias, inventario.Gabinete, idDocumento, cancelacion);
            if (resuelta.Scope.ScopeKey != ambito.ScopeKey || !string.Equals(resuelta.Scope.Alias, ambito.Alias, StringComparison.OrdinalIgnoreCase))
                throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_CONFLICT");
            var identidad = resuelta with { Scope = ambito };
            try
            {
                var resultado = await disponibilidad.ConsultarDisponibilidadPersistidaAsync(identidad, 2000, cancelacion);
                var preparacionSolicitada = resultado.PuedePreparar;
                if (preparacionSolicitada)
                {
                    var operacion = await preparacion.SolicitarPreparacionDocumentoAsync(identidad, resultado.Sello, usuarioId, requestId!, cancelacion);
                    if (operacion is null) throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
                    resultado = await disponibilidad.ConsultarDisponibilidadPersistidaAsync(identidad, 2000, cancelacion);
                    if (resultado.PuedePreparar) throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
                }
                observaciones.Add((identidad, resultado.Sello));
                var documento = new SolicitudDocumentoProyeccion { Identidad = identidad, Estado = resultado.Estado, MotivoDisponibilidad = resultado.Motivo,
                    VersionOrigen = resultado.Version, ReferenciaExtraccion = resultado.Extraccion,
                    Fragmentos = resultado.Fragmentos.Select(f => new SolicitudFragmentoReferencia { ReferenciaExtraccion = resultado.Extraccion!,
                        IdFragmento = f.Id, ReferenciaArchivo = f.Archivo, Pagina = f.Pagina, Orden = f.Orden }).ToArray() };
                SolicitudContextoReglas.ValidarProyeccion(ambito, new() { IdentidadResuelta = identidadContexto, EventoOrigen = eventoOrigen,
                    Documentos = [documento] });
                documentos.Add(documento);
                // Identidades de diagnóstico: no copiar gabinete, radicado, texto ni valores upstream a los logs.
                var decision = preparacionSolicitada ? "preparation_requested" : resultado.Estado switch
                {
                    "ready" or "partial" => "result_reused",
                    "excluded" => "excluded",
                    "paused" => "paused",
                    _ => "observed"
                };
                logger.LogDebug("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentId={DocumentId} sourceId={SourceId} versionRef={VersionRef} extractionRef={ExtractionRef} policyDecision={PolicyDecision}",
                    requestId, usuarioId, "document", "IndexarContextoSolicitud", "NONE", resultado.Estado, reloj.ElapsedMilliseconds,
                    idDocumento, StorageProcessingCanonicalIdentity.Document(identidad).Digest,
                    resultado.Version is null ? null : StorageProcessingCanonicalIdentity.Encode("solicitud-log-version-v1", resultado.Version).Digest,
                    resultado.Extraccion is null ? null : StorageProcessingCanonicalIdentity.Encode("solicitud-log-extraction-v1", resultado.Extraccion).Digest, decision);
            }
            catch (OperationCanceledException) { throw; }
            catch (StorageProcessingException causa) when (causa.Code is "STORAGE_PROCESSING_FILE_BUDGET" or "STORAGE_PROCESSING_REFERENCE_BUDGET"
                or "SOLICITUD_CONTEXTO_REFERENCIA_INVALIDA" or "SOLICITUD_CONTEXTO_EXTRACCION_INVALIDA" or "SOLICITUD_CONTEXTO_FRAGMENTO_INVALIDO"
                or "SOLICITUD_CONTEXTO_DOCUMENTO_INVALIDO")
            {
                documentos.Add(new() { Identidad = identidad, Estado = "failed", MotivoDisponibilidad = causa.Code });
                logger.LogWarning("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentId={DocumentId} sourceId={SourceId}",
                    requestId, usuarioId, "document", "IndexarContextoSolicitud", causa.Code, "failed", reloj.ElapsedMilliseconds,
                    idDocumento, StorageProcessingCanonicalIdentity.Document(identidad).Digest);
            }
        }
        if (documentos.Sum(d => (long)d.Fragmentos.Count) > 2000)
            throw new StorageProcessingException("SOLICITUD_CONTEXTO_LIMITE_EXCEDIDO");
        var vigente = await ConsultarInventarioIndexacionAsync(solicitud, actor, requestId!, cancelacion);
        if (vigente.Gabinete != inventario.Gabinete || vigente.Radicado != inventario.Radicado || vigente.Origen != inventario.Origen
            || vigente.IdRespuestaRadicado != inventario.IdRespuestaRadicado || vigente.IdRutaWorkflow != inventario.IdRutaWorkflow
            || vigente.IdTareaWorkflow != inventario.IdTareaWorkflow || !vigente.Documentos.Order().SequenceEqual(inventario.Documentos.Order()))
            throw new StorageProcessingException("SOLICITUD_INDEXACION_INVENTARIO_CAMBIO");
        foreach (var observacion in observaciones)
            if ((await disponibilidad.ConsultarDisponibilidadPersistidaAsync(observacion.Identidad, 2000, cancelacion)).Sello != observacion.Sello)
                throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
        var particion = "solicitud-index:" + identidadContexto;
        var checkpoint = await eventos.ConsultarCheckpointAsync(ambito, particion, "solicitud-index", "revision", cancelacion);
        var seguimiento = new SolicitudSeguimientoIndexacion { UsuarioGestion = usuarioId, UsuarioDocumental = usuarioDa,
            Empresa = empresa, Modulo = modulo, Origen = inventario.Origen, Radicado = inventario.Radicado, Tipo = inventario.Tipo,
            RutaWorkflow = inventario.IdRutaWorkflow, TareaWorkflow = inventario.IdTareaWorkflow,
            RespuestaRadicado = inventario.Origen == "GESTION_RESPUESTA" ? inventario.IdRespuestaRadicado : null,
            ModoWorkflow = inventario.IdTareaWorkflow.HasValue ? (solicitud.WorkflowAccessMode ?? "GESTION_RESPUESTA").Trim().ToUpperInvariant() : null };
        var contexto = await indices.GuardarProyeccionAsync(ambito, new() { IdentidadResuelta = identidadContexto,
            Seguimiento = seguimiento, ReservaSeguimiento = reserva,
            EventoOrigen = eventoOrigen, RevisionEsperada = actual?.Contexto.ContextVersion ?? 0, Radicado = inventario.Radicado,
            IdTareaWf = inventario.IdTareaWorkflow, IdSolicitud = reserva is null ? inventario.IdRespuestaRadicado : actual?.Contexto.IdSolicitud, InventarioCompleto = true, Documentos = documentos,
            Checkpoint = new() { Particion = particion, Proceso = "solicitud-index", Tipo = "revision",
                Cursor = (actual?.Contexto.ContextVersion ?? 0) + 1, RevisionEsperada = checkpoint?.Revision ?? 0 } }, cancelacion);
        logger.LogInformation("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} contextId={ContextId} contextVersion={ContextVersion} radicadoRef={RadicadoRef} idTareaWf={IdTareaWf} inventoryComplete={InventoryComplete} documentsFound={DocumentsFound} documentsIndexed={DocumentsIndexed} documentsReady={DocumentsReady} documentsPending={DocumentsPending} documentsProcessing={DocumentsProcessing} documentsPaused={DocumentsPaused} documentsExcluded={DocumentsExcluded} documentsPartial={DocumentsPartial} documentsFailed={DocumentsFailed} documentsUnsupported={DocumentsUnsupported} documentsStale={DocumentsStale}",
            requestId, usuarioId, "commit", "IndexarContextoSolicitud", "NONE", contexto.ContextStatus, reloj.ElapsedMilliseconds,
            contexto.Id, contexto.ContextVersion,
            contexto.Radicado is null ? null : StorageProcessingCanonicalIdentity.Encode("solicitud-log-radicado-v1", ambito.ScopeKey, contexto.Radicado).Digest,
            contexto.IdTareaWf, contexto.InventoryComplete, contexto.DocumentsFound, contexto.DocumentsIndexed, contexto.DocumentsReady,
            contexto.DocumentsPending, contexto.DocumentsProcessing, contexto.DocumentsPaused, contexto.DocumentsExcluded,
            contexto.DocumentsPartial, contexto.DocumentsFailed, contexto.DocumentsUnsupported, contexto.DocumentsStale);
        return contexto;
    }

    /// <summary>Reutiliza el recorrido de seguridad existente y rechaza inventarios incompletos antes de efectos de preparación o persistencia.</summary>
    /// <param name="entrada">Referencias completadas en servidor.</param>
    /// <param name="actor">Principal autenticado.</param>
    /// <param name="requestId">Correlación segura.</param>
    /// <param name="cancelacion">Cancelación de lecturas.</param>
    /// <returns>Inventario acreditado, con hasta 200 documentos autorizados; nunca un vacío fabricado.</returns>
    private async Task<InventarioContextoSolicitud> ConsultarInventarioIndexacionAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string requestId, CancellationToken cancelacion)
    {
        var respuesta = await consultas.ConsultarContextoSolicitudAsync(entrada, actor, requestId, cancelacion);
        if (!respuesta.success) throw new StorageProcessingException(respuesta.message ?? "SOL_CTX_READ_FAILED",
            (respuesta as ResultadoConsultaConCausa)?.Causa);
        if (respuesta is not ResultadoConsultaConInventario resultado || !resultado.Inventario.Completo || resultado.Inventario.Documentos.Count > 200)
            throw new StorageProcessingException("SOLICITUD_INDEXACION_INVENTARIO_INCOMPLETO");
        return resultado.Inventario;
    }

    /// <summary>Obtiene el radicado candidato para la tarea sola; la consulta siguiente aplica todas las reglas RA/WF existentes.</summary>
    /// <param name="entrada">Request interno de indexación.</param>
    /// <param name="actor">Claims del servidor.</param>
    /// <param name="usuarioId">Usuario Gestión positivo.</param>
    /// <param name="cancelacion">Cancelación de resolución.</param>
    /// <returns>Request original o copia completada; no altera contratos de consulta online.</returns>
    private async Task<SolicitudDocumentalContextRequestDto> CompletarReferenciaTareaAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, int usuarioId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        if (!string.Equals(entrada.ResolutionSource, "WORKFLOW", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(entrada.Radicado)) return entrada;
        if (entrada.IdTareaWorkflow is not > 0 or > int.MaxValue) throw new StorageProcessingException("SOL_CTX_INVALID_REQUEST");
        var identidad = await workflow.ResolveAsync(usuarioId);
        cancelacion.ThrowIfCancellationRequested();
        if (!identidad.success || identidad.data is null || entrada.IdRutaWorkflow.HasValue && entrada.IdRutaWorkflow != identidad.data.IdRutaWorkflow)
            throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
        var alias = ObtenerClaimIndexacion(actor, "defaulaliaswf") ?? throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
        var radicado = await tareas.ConsultarRadicadoTareaAsync(identidad.data.IdRutaWorkflow, checked((int)entrada.IdTareaWorkflow.Value), alias, cancelacion);
        return new() { ResolutionSource = entrada.ResolutionSource, Radicado = radicado, Tipo = entrada.Tipo,
            IdRutaWorkflow = identidad.data.IdRutaWorkflow, IdTareaWorkflow = entrada.IdTareaWorkflow,
            WorkflowAccessMode = entrada.WorkflowAccessMode, IdRespuestaRadicado = entrada.IdRespuestaRadicado, Limits = entrada.Limits };
    }

    /// <summary>Rechaza claims ausentes, vacíos o duplicados en lugar de escoger un valor ambiguo.</summary>
    /// <param name="actor">Principal del host.</param>
    /// <param name="tipo">Tipo exacto del claim esperado.</param>
    /// <returns>Valor único normalizado o null.</returns>
    private static string? ObtenerClaimIndexacion(ClaimsPrincipal actor, string tipo)
    {
        var valores = actor.FindAll(tipo).ToArray();
        return valores.Length == 1 && !string.IsNullOrWhiteSpace(valores[0].Value) ? valores[0].Value.Trim() : null;
    }
}
