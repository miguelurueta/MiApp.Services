using System.Diagnostics;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.DocumentExtraction;

/// <summary>Adapta resultados comunes sin producir extracción; separa preparación de fondo y lectura online.</summary>
public interface ISolicitudDocumentalExtractionService
{
    /// <summary>Transforma una observación común en referencias para el commit CAS del indexador existente.</summary>
    /// <param name="identidad">Documento del inventario autorizado por el indexador.</param>
    /// <param name="resultado">Disponibilidad y referencias observadas en el núcleo, sin texto.</param>
    /// <param name="identidadContexto">Identidad real del contexto del actor.</param>
    /// <param name="eventoOrigen">Evento estable de admisión o reconciliación.</param>
    /// <param name="cancelacion">Cancelación antes de preparar la proyección.</param>
    /// <returns>Proyección validada, sin persistirla ni admitir jobs por cuenta propia.</returns>
    Task<SolicitudDocumentoProyeccion> PrepararReferenciasDocumentoAsync(StorageProcessingIdentity identidad,
        DisponibilidadPersistidaDocumento resultado, string identidadContexto, string eventoOrigen, CancellationToken cancelacion = default);

    /// <summary>Autoriza el inventario actual y lee únicamente asociaciones preparadas y resultados comunes vigentes.</summary>
    /// <param name="entrada">Referencias de solicitud y límites contractuales actuales.</param>
    /// <param name="actor">Principal autenticado del servidor.</param>
    /// <param name="requestId">Correlación segura, independiente del contenido documental.</param>
    /// <param name="cancelacion">Cancelación de todas las etapas.</param>
    /// <returns>Datos preparados y limitados para la integración posterior de la tool; no escribe ni extrae.</returns>
    Task<SolicitudDocumentalContextResponseDto> LeerReferenciasPreparadasAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default);
}

/// <summary>Reutiliza autorización, inventario e índice existentes; nunca invoca preparación desde la lectura online.</summary>
/// <param name="consultas">Caso de uso de metadata y pertenencia actual de Radicación/Workflow/respuesta.</param>
/// <param name="indices">Lectura de asociaciones y revisión; la escritura permanece en el indexador.</param>
/// <param name="identidades">Ámbito y documento canónicos resueltos por el servidor.</param>
/// <param name="disponibilidad">Disponibilidad persistida sin abrir originales.</param>
/// <param name="lector">Lector común preparado OCR/Office con ACL y revalidación propias.</param>
/// <param name="opciones">Mapa de ámbitos del servidor, sin usar el gate OCR para conceder acceso.</param>
/// <param name="logger">Eventos correlacionados sin contenido ni valores sensibles.</param>
public sealed class SolicitudDocumentalExtractionService(ISolicitudDocumentalContextService consultas,
    ISolicitudDocumentalContextIndexRepository indices, IStorageProcessingIdentityResolver identidades,
    IDisponibilidadPersistidaProcesamientoService disponibilidad, IStorageProcessingPreparedTextReadService lector,
    IOptions<StorageProcessingOptions> opciones, ILogger<SolicitudDocumentalExtractionService> logger) : ISolicitudDocumentalExtractionService
{
    private const int MaximoTokensEstimados = 4000;

    /// <summary>Conserva versión, extracción, fragmentos y páginas del núcleo para su confirmación atómica por el indexador.</summary>
    /// <param name="identidad">Identidad previamente autorizada en el inventario de fondo.</param>
    /// <param name="resultado">Observación común ya obtenida por el indexador.</param>
    /// <param name="identidadContexto">Identidad canónica efectiva del contexto.</param>
    /// <param name="eventoOrigen">Evento del commit CAS existente.</param>
    /// <param name="cancelacion">Cancelación antes de construir referencias.</param>
    /// <returns>Proyección sin texto, sin resumen generado y sin efectos de persistencia o extracción.</returns>
    public Task<SolicitudDocumentoProyeccion> PrepararReferenciasDocumentoAsync(StorageProcessingIdentity identidad,
        DisponibilidadPersistidaDocumento resultado, string identidadContexto, string eventoOrigen, CancellationToken cancelacion = default)
    {
        cancelacion.ThrowIfCancellationRequested();
        var documento = new SolicitudDocumentoProyeccion
        {
            Identidad = identidad, Estado = resultado.Estado, MotivoDisponibilidad = resultado.Motivo,
            VersionOrigen = resultado.Version, ReferenciaExtraccion = resultado.Extraccion,
            Fragmentos = resultado.Fragmentos.Select(f => new SolicitudFragmentoReferencia
            {
                ReferenciaExtraccion = resultado.Extraccion!, IdFragmento = f.Id, ReferenciaArchivo = f.Archivo,
                Pagina = f.Pagina, Orden = f.Orden
            }).ToArray()
        };
        SolicitudContextoReglas.ValidarProyeccion(identidad.Scope, new()
        {
            IdentidadResuelta = identidadContexto, EventoOrigen = eventoOrigen, Documentos = [documento]
        });
        return Task.FromResult(documento);
    }

    /// <summary>Lee texto de asociaciones preparadas, con límites globales y rechazo completo de carreras de revisión o permisos.</summary>
    /// <param name="entrada">Solicitud validada por el caso de uso de metadata existente.</param>
    /// <param name="actor">Actor autenticado que determina ámbito e identidad de contexto.</param>
    /// <param name="requestId">Correlación validada, sin texto libre o rutas.</param>
    /// <param name="cancelacion">Cancelación propagada sin convertirla en fallo documental.</param>
    /// <returns>Respuesta de datos para la tool; summary permanece null y una salida limitada conserva partial.</returns>
    public async Task<SolicitudDocumentalContextResponseDto> LeerReferenciasPreparadasAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default)
    {
        var reloj = Stopwatch.StartNew();
        var usuarioId = 0;
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            if (!Regex.IsMatch(requestId ?? "", @"\A[A-Za-z0-9:_.-]{1,120}\z"))
                throw new StorageProcessingException("SOLICITUD_INDEXACION_CORRELACION_INVALIDA");
            var inicial = await ConsultarInventarioLecturaAsync(entrada, actor, requestId!, cancelacion);
            var inventario = inicial.Inventario;
            var ambito = ResolverAmbitoLectura(actor, out var usuarioDocumental, out usuarioId);
            var identidadContexto = inventario.ObtenerIdentidadContexto(usuarioDocumental);
            var preparado = await indices.ConsultarContextoAsync(ambito, identidadContexto, cancelacion);
            var salida = new SolicitudDocumentalContextResponseDto
            {
                RequestedLimits = inicial.data!.RequestedLimits, AgentContext = inicial.data.AgentContext,
                SourceCoverage = new() { InventoryComplete = inventario.Completo, AuthorizedDocumentsEvaluated = inventario.Documentos.Count, DocumentsFound = inventario.Documentos.Count }
            };
            salida.AgentContext.Sources.Clear();
            salida.AgentContext.MissingData.Remove("PREPARED_CONTEXT_NOT_INTEGRATED");
            var observaciones = new List<(StorageProcessingIdentity Identidad, string Sello)>();
            var preparadosVigentes = new HashSet<long>();
            var caracteres = 0;
            var tokens = 0;
            foreach (var idDocumento in inventario.Documentos.Order())
            {
                var identidad = await identidades.ResolveAsync(ambito.Alias, inventario.Gabinete, idDocumento, cancelacion);
                if (identidad.Scope.ScopeKey != ambito.ScopeKey || !string.Equals(identidad.Scope.Alias, ambito.Alias, StringComparison.OrdinalIgnoreCase))
                    throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_CONFLICT");
                identidad = identidad with { Scope = ambito };
                var estado = await disponibilidad.ConsultarDisponibilidadPersistidaAsync(identidad, 2000, cancelacion);
                observaciones.Add((identidad, estado.Sello));
                var clave = StorageProcessingCanonicalIdentity.Document(identidad).Digest;
                var asociacion = preparado?.Documentos.SingleOrDefault(d => d.SourceKey == clave);
                var fragmentos = preparado?.Fragmentos.Where(f => f.DocumentContextId == asociacion?.Id)
                    .OrderBy(f => f.SelectionOrder).ToArray() ?? [];
                var vigente = asociacion is not null && asociacion.StableSourceId == clave && asociacion.Gabinete == identidad.Cabinet
                    && asociacion.IdDocumento == identidad.DocumentId && asociacion.SourceVersion == estado.Version
                    && asociacion.ExtractionRef == estado.Extraccion;
                var razon = estado.Motivo ?? "current_common_result";
                var disponibilidadDocumento = estado.Estado;
                if (estado.Estado is "ready" or "partial" && (!vigente || fragmentos.Length == 0))
                {
                    disponibilidadDocumento = asociacion is null ? "pending" : "stale";
                    razon = asociacion is null ? "references_not_prepared" : "prepared_reference_stale";
                }
                var estadoCobertura = disponibilidadDocumento;
                if (salida.Documents.Count >= salida.RequestedLimits.MaxDocuments)
                {
                    ContarDisponibilidadFuente(salida.SourceCoverage, estadoCobertura);
                    continue;
                }
                var elegidos = fragmentos.Take(salida.RequestedLimits.MaxFragmentsPerDocument).ToArray();
                var documentoTruncado = entrada.IncluirFragmentos && fragmentos.Length > elegidos.Length;
                salida.AgentContext.Limits.Truncated |= documentoTruncado;
                var documentosFragmentos = new List<SolicitudDocumentFragmentDto>();
                if (entrada.IncluirFragmentos && vigente && disponibilidadDocumento is "ready" or "partial" && elegidos.Length > 0)
                {
                    if (elegidos.Any(f => f.ExtractionRef != estado.Extraccion || f.PageNumber <= 0)
                        || elegidos.Select(f => f.FragmentId).Distinct(StringComparer.Ordinal).Count() != elegidos.Length)
                        throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
                    var textos = await lector.LeerFragmentosPreparadosAsync(identidad, usuarioDocumental, estado.Version!,
                        estado.Extraccion!, elegidos.Select(f => f.FragmentId).ToArray(), cancelacion);
                    if (textos.Count != elegidos.Length || !textos.Select(f => f.ReferenceKey).SequenceEqual(elegidos.Select(f => f.FragmentId), StringComparer.Ordinal)
                        || textos.Where((f, i) => f.PageNumber != elegidos[i].PageNumber
                            || StorageProcessingCanonicalIdentity.Number(f.ManifestFileId) != elegidos[i].SourceFileRef).Any())
                        throw new StorageProcessingException("STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID");
                    foreach (var texto in textos)
                    {
                        var seleccionado = SanitizarYLimitarFragmento(texto.Text, salida.RequestedLimits.MaxCharacters - caracteres,
                            MaximoTokensEstimados - tokens, out var estimados, out var truncado);
                        if (truncado) { salida.AgentContext.Limits.Truncated = true; documentoTruncado = true; }
                        if (string.IsNullOrWhiteSpace(seleccionado))
                        {
                            if (caracteres >= salida.RequestedLimits.MaxCharacters || tokens >= MaximoTokensEstimados)
                            { salida.AgentContext.Limits.Truncated = true; documentoTruncado = true; }
                            continue;
                        }
                        preparadosVigentes.Add(idDocumento);
                        caracteres += seleccionado.Length;
                        tokens += estimados;
                        documentosFragmentos.Add(new() { FragmentId = texto.ReferenceKey, SourceFileRef = StorageProcessingCanonicalIdentity.Number(texto.ManifestFileId), Page = texto.PageNumber, Text = seleccionado });
                        salida.AgentContext.Sources.Add(new()
                        {
                            SourceType = "solicitud", StableSourceId = clave, SourceVersion = estado.Version,
                            ExtractionRef = estado.Extraccion, FragmentId = texto.ReferenceKey,
                            ContextRequestId = salida.AgentContext.ContextRequestId,
                            Usage = "Texto documental autorizado y limitado; conservar su procedencia."
                        });
                    }
                    if (documentosFragmentos.Count < elegidos.Length || documentoTruncado)
                    {
                        disponibilidadDocumento = "partial";
                        razon = documentoTruncado ? "output_limit" : "common_text_empty";
                    }
                    if (documentosFragmentos.Count == 0 && !documentoTruncado)
                    {
                        disponibilidadDocumento = "failed";
                        razon = "common_text_empty";
                    }
                }
                if (razon == "common_text_empty") estadoCobertura = disponibilidadDocumento;
                ContarDisponibilidadFuente(salida.SourceCoverage, estadoCobertura);
                if (!entrada.IncluirFragmentos)
                {
                    if (vigente && disponibilidadDocumento is "ready" or "partial" && fragmentos.Length > 0) preparadosVigentes.Add(idDocumento);
                    salida.AgentContext.Sources.Add(new()
                    {
                        SourceType = "solicitud", StableSourceId = clave, SourceVersion = estado.Version, ExtractionRef = estado.Extraccion,
                        ContextRequestId = salida.AgentContext.ContextRequestId, Usage = "Referencia documental autorizada; el consumidor omitió fragmentos."
                    });
                }
                salida.Documents.Add(new()
                {
                    StableSourceId = clave, SourceVersion = estado.Version, ExtractionRef = estado.Extraccion,
                    Availability = disponibilidadDocumento, AvailabilityReason = razon, Summary = null, Fragments = documentosFragmentos
                });
                logger.LogDebug("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentId={DocumentId} sourceId={SourceId} versionRef={VersionRef} extractionRef={ExtractionRef} fragmentsReturned={FragmentsReturned}",
                    requestId, usuarioId, "prepared-document", "LeerReferenciasPreparadas", "NONE", disponibilidadDocumento,
                    reloj.ElapsedMilliseconds, idDocumento, clave,
                    estado.Version is null ? null : StorageProcessingCanonicalIdentity.Encode("solicitud-log-version-v1", estado.Version).Digest,
                    estado.Extraccion is null ? null : StorageProcessingCanonicalIdentity.Encode("solicitud-log-extraction-v1", estado.Extraccion).Digest,
                    documentosFragmentos.Count);
            }
            var actual = await ConsultarInventarioLecturaAsync(entrada, actor, requestId!, cancelacion);
            if (actual.Inventario != inventario && (actual.Inventario.ObtenerIdentidadContexto(usuarioDocumental) != identidadContexto
                || actual.Inventario.Completo != inventario.Completo || !actual.Inventario.Documentos.Order().SequenceEqual(inventario.Documentos.Order())))
                throw new StorageProcessingException("SOLICITUD_INDEXACION_INVENTARIO_CAMBIO");
            var revision = await indices.ConsultarContextoAsync(ambito, identidadContexto, cancelacion);
            if (revision?.Contexto.ContextVersion != preparado?.Contexto.ContextVersion || revision?.Contexto.Id != preparado?.Contexto.Id)
                throw new StorageProcessingException("SOLICITUD_CONTEXTO_REVISION_CONFLICTO");
            foreach (var observacion in observaciones)
                if ((await disponibilidad.ConsultarDisponibilidadPersistidaAsync(observacion.Identidad, 2000, cancelacion)).Sello != observacion.Sello)
                    throw new StorageProcessingException("STORAGE_PROCESSING_OBSERVATION_CONFLICT");
            cancelacion.ThrowIfCancellationRequested();
            salida.SourceCoverage.DocumentsReturned = salida.Documents.Count;
            salida.SourceCoverage.DocumentsWithFragments = salida.Documents.Count(d => d.Fragments.Count > 0);
            salida.SourceCoverage.UnpreparedDocuments = inventario.Documentos.Count - preparadosVigentes.Count;
            salida.AgentContext.Limits.Truncated |= !inventario.Completo || inventario.Documentos.Count > salida.Documents.Count;
            salida.AgentContext.ContextStatus = inventario.Completo && inventario.Documentos.Count == 0 ? "empty"
                : !salida.AgentContext.Limits.Truncated && salida.Documents.Count == inventario.Documentos.Count
                    && salida.Documents.All(d => d.Availability == "ready" && (!entrada.IncluirFragmentos || d.Fragments.Count > 0)) ? "ready"
                : salida.AgentContext.Limits.Truncated ? "partial"
                : salida.Documents.Count > 0 && salida.Documents.All(d => d.Availability == "failed") ? "failed"
                : salida.Documents.Count > 0 && salida.Documents.All(d => d.Availability == "stale") ? "stale" : "partial";
            if (salida.AgentContext.Limits.Truncated) salida.AgentContext.Warnings.Add("PREPARED_OUTPUT_LIMIT_REACHED");
            if (salida.Documents.Any(d => d.Availability is not ("ready" or "partial"))) salida.AgentContext.MissingData.Add("PREPARED_SOURCES_UNAVAILABLE");
            logger.LogInformation("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentsReturned={DocumentsReturned} fragmentsReturned={FragmentsReturned} estimatedTokens={EstimatedTokens}",
                requestId, usuarioId, "prepared-read", "LeerReferenciasPreparadas", "NONE", salida.AgentContext.ContextStatus,
                reloj.ElapsedMilliseconds, salida.Documents.Count, salida.Documents.Sum(d => d.Fragments.Count), tokens);
            return salida;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception causa)
        {
            var codigo = causa is StorageProcessingException controlada
                ? NormalizarCodigoRegistroPreparado(controlada.Code) : "SOL_CTX_READ_FAILED";
            logger.LogWarning("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs}",
                Regex.IsMatch(requestId ?? "", @"\A[A-Za-z0-9:_.-]{1,120}\z") ? requestId : "invalid-request-id",
                usuarioId, "prepared-read", "LeerReferenciasPreparadas", codigo, "failed", reloj.ElapsedMilliseconds);
            if (causa is StorageProcessingException) throw;
            throw new StorageProcessingException("SOL_CTX_READ_FAILED", causa);
        }
    }

    /// <summary>Limita el diagnóstico registrado a códigos conocidos; una cadena con forma de código no acredita que sea segura.</summary>
    /// <param name="codigo">Código interno de una excepción conservada; no se registra su mensaje ni su causa.</param>
    /// <returns>Código conocido del recorrido o SOL_CTX_READ_FAILED cuando no puede clasificarse sin publicar contenido arbitrario.</returns>
    private static string NormalizarCodigoRegistroPreparado(string codigo) => codigo switch
    {
        "SOL_CTX_UNAUTHORIZED" or "SOL_CTX_FORBIDDEN" or "SOL_CTX_INVALID_REQUEST" or "SOL_CTX_NOT_FOUND"
            or "SOL_CTX_AMBIGUOUS" or "SOL_CTX_REFERENCE_CONFLICT" or "SOL_CTX_READ_FAILED"
            or "GD_DOCUMENT_CONTEXT_INVALID_REQUEST" or "GD_DOCUMENT_CONTEXT_SOURCE_INVALID"
            or "GD_DOCUMENT_CONTEXT_FORBIDDEN" or "GD_DOCUMENT_CONTEXT_NOT_FOUND" or "GD_DOCUMENT_CONTEXT_AMBIGUOUS"
            or "GD_DOCUMENT_CONTEXT_WORKFLOW_MISMATCH" or "GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID"
            or "GD_LISTA_DOCUMENTOS_QUERY_ERROR" or "STORAGE_PROCESSING_SCOPE_MISSING" or "STORAGE_PROCESSING_SCOPE_INVALID"
            or "STORAGE_PROCESSING_ALIAS_UNKNOWN" or "STORAGE_PROCESSING_CABINET_UNRESOLVED"
            or "STORAGE_PROCESSING_IDENTITY_CONFLICT" or "STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID"
            or "STORAGE_PROCESSING_PREPARED_ARTIFACT_MISSING" or "STORAGE_PROCESSING_PREPARED_READ_FAILED"
            or "STORAGE_PROCESSING_PREPARED_STALE" or "STORAGE_PROCESSING_OBSERVATION_CONFLICT"
            or "SOLICITUD_INDEXACION_CORRELACION_INVALIDA" or "SOLICITUD_INDEXACION_INVENTARIO_CAMBIO"
            or "SOLICITUD_CONTEXTO_REVISION_CONFLICTO" => codigo,
        _ => "SOL_CTX_READ_FAILED"
    };

    /// <summary>Incrementa un único contador por fuente autorizada, independiente de su selección en la salida.</summary>
    /// <param name="cobertura">Acumulador del inventario autorizado actual.</param>
    /// <param name="estado">Estado persistido y contrastado con sus referencias vigentes.</param>
    private static void ContarDisponibilidadFuente(SolicitudSourceCoverageDto cobertura, string estado)
    {
        switch (estado)
        {
            case "ready": cobertura.DocumentsReady++; break;
            case "pending": cobertura.DocumentsPending++; break;
            case "processing": cobertura.DocumentsProcessing++; break;
            case "paused": cobertura.DocumentsPaused++; break;
            case "excluded": cobertura.DocumentsExcluded++; break;
            case "partial": cobertura.DocumentsPartial++; break;
            case "failed": cobertura.DocumentsFailed++; break;
            case "unsupported": cobertura.DocumentsUnsupported++; break;
            case "stale": cobertura.DocumentsStale++; break;
            default: throw new StorageProcessingException("GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID");
        }
    }

    /// <summary>Reutiliza la autorización completa y exige el inventario interno del caso de uso existente.</summary>
    /// <param name="entrada">Referencias de la solicitud sin reinterpretarlas.</param>
    /// <param name="actor">Principal autenticado que acredita pertenencia al contexto.</param>
    /// <param name="requestId">Correlación validada.</param>
    /// <param name="cancelacion">Cancelación del recorrido de metadata.</param>
    /// <returns>Inventario autorizado; preserva la causa interna de resultados fallidos sin excepción.</returns>
    private async Task<ResultadoConsultaConInventario> ConsultarInventarioLecturaAsync(SolicitudDocumentalContextRequestDto entrada,
        ClaimsPrincipal actor, string requestId, CancellationToken cancelacion)
    {
        var respuesta = await consultas.ConsultarContextoSolicitudAsync(entrada, actor, requestId, cancelacion);
        if (!respuesta.success)
        {
            var causa = (respuesta as ResultadoConsultaConCausa)?.Causa;
            if (causa is null && respuesta.meta?.Metadata?.GetValueOrDefault("TechnicalCode") is string codigo
                && codigo != respuesta.message && (Regex.IsMatch(codigo, @"\A[A-Z][A-Z0-9_]{1,119}\z")
                    || Regex.IsMatch(codigo, @"\ARESULTADO_-?[0-9]{1,10}\z")))
            {
                causa = new StorageProcessingException(codigo);
                if (codigo.StartsWith("RESULTADO_", StringComparison.Ordinal)
                    && int.TryParse(codigo.AsSpan("RESULTADO_".Length), out var resultadoMotor) && resultadoMotor != 0)
                    causa.Data["CodigoResultadoListado"] = resultadoMotor;
            }
            var fallo = new StorageProcessingException(respuesta.message ?? "SOL_CTX_READ_FAILED", causa);
            if (respuesta.meta?.Metadata?.GetValueOrDefault("Stage") is string etapa
                && etapa is "validate" or "context" or "read-rows" or "read-total" or "boundary" or "action")
                fallo.Data["SolicitudMetadataStage"] = etapa;
            throw fallo;
        }
        return respuesta as ResultadoConsultaConInventario ?? throw new StorageProcessingException("GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID");
    }

    /// <summary>Contrasta los claims del actor con el mapa de ámbitos configurado, sin admitir alias desde HTTP.</summary>
    /// <param name="actor">Actor ya autenticado y autorizado por el caso de uso.</param>
    /// <param name="usuarioDocumental">Identificador DocuArchi positivo acreditado.</param>
    /// <param name="usuarioGestion">Identificador administrativo positivo para correlación.</param>
    /// <returns>Ámbito canónico del servidor; un actor incompleto o mapeo ambiguo se rechaza.</returns>
    private StorageProcessingScope ResolverAmbitoLectura(ClaimsPrincipal actor, out long usuarioDocumental, out int usuarioGestion)
    {
        if (actor.Identity?.IsAuthenticated != true) throw new StorageProcessingException("SOL_CTX_UNAUTHORIZED");
        var alias = actor.Claims.FirstOrDefault(c => c.Type.Equals("defaulalias", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!long.TryParse(actor.Claims.FirstOrDefault(c => c.Type.Equals("IdUsuarioDa", StringComparison.OrdinalIgnoreCase))?.Value, out usuarioDocumental)
            || usuarioDocumental <= 0 || !int.TryParse(actor.Claims.FirstOrDefault(c => c.Type.Equals("usuarioid", StringComparison.OrdinalIgnoreCase))?.Value, out usuarioGestion)
            || usuarioGestion <= 0 || string.IsNullOrWhiteSpace(alias)) throw new StorageProcessingException("SOL_CTX_FORBIDDEN");
        var mapas = opciones.Value.BaseScopes.Where(p => p.Key.Equals(alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (mapas.Length != 1) throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_MISSING");
        return new(alias.ToLowerInvariant(), StorageProcessingCanonicalIdentity.Required(mapas[0].Value, 120));
    }

    /// <summary>Remueve controles no imprimibles y limita el texto por UTF-16 y tokens estimados, sin dividir un carácter Unicode.</summary>
    /// <param name="texto">Texto del resultado común autorizado.</param>
    /// <param name="caracteresDisponibles">Presupuesto UTF-16 restante de toda la respuesta.</param>
    /// <param name="tokensDisponibles">Presupuesto restante; se estima un token por cuatro caracteres Unicode.</param>
    /// <param name="tokensEstimados">Consumo estimado del texto efectivamente entregado.</param>
    /// <param name="truncado">True cuando se omite contenido por presupuesto.</param>
    /// <returns>Texto limitado; conservar su fragmentId original no implica que se entregue todo su contenido.</returns>
    private static string SanitizarYLimitarFragmento(string texto, int caracteresDisponibles, int tokensDisponibles,
        out int tokensEstimados, out bool truncado)
    {
        var salida = new StringBuilder(); var caracteresUnicode = 0; truncado = false;
        foreach (var caracter in texto.EnumerateRunes())
        {
            if (Rune.IsControl(caracter) && caracter.Value is not (9 or 10 or 13)) continue;
            if (salida.Length + caracter.Utf16SequenceLength > caracteresDisponibles || caracteresUnicode >= tokensDisponibles * 4)
            { truncado = true; break; }
            salida.Append(caracter.ToString()); caracteresUnicode++;
        }
        tokensEstimados = (caracteresUnicode + 3) / 4;
        return salida.ToString();
    }
}
