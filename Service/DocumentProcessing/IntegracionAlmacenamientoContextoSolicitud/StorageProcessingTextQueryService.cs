using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Consulta texto común con autorización y vigencia antes de conteos/paginación; nunca solicita extracción.</summary>
public interface IStorageProcessingTextQueryService
{
    /// <summary>Lee una página de texto de un documento visible y vigente.</summary>
    /// <param name="documentId">Identificador público del documento.</param>
    /// <param name="request">Gabinete, archivo opcional y paginación.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Disponibilidad, versión y fragmentos seguros; invisible produce rechazo controlado.</returns>
    Task<StorageProcessingDocumentTextDto> ConsultarTextoDocumentoAsync(long documentId, StorageProcessingTextQueryDto request, CancellationToken cancellationToken = default);

    /// <summary>Busca literalmente dentro de un gabinete acreditado.</summary>
    /// <param name="request">Consulta, gabinete y paginación acotada.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Total exacto del conjunto autorizado/vigente y su página; exceso de presupuesto se rechaza sin resultados parciales.</returns>
    Task<StorageProcessingSearchPageDto> BuscarTextoGabineteAsync(StorageProcessingSearchQueryDto request, CancellationToken cancellationToken = default);
}

/// <summary>Reutiliza identidad, permisos, inspección de archivos y fragmentos comunes sin llamar admisión ni workers.</summary>
/// <param name="currentUser">Identidad y alias autenticados del servidor.</param>
/// <param name="authorization">Permiso documental persistido y vigente.</param>
/// <param name="identities">Resolvedor de gabinete y ámbito de base.</param>
/// <param name="queries">Consulta parametrizada de candidatos y fragmentos.</param>
/// <param name="intents">Lectura de intención de extracción.</param>
/// <param name="policies">Política para distinguir exclusión de ausencia de extracción.</param>
/// <param name="dispatches">Lectura de archivos del manifiesto confirmado.</param>
/// <param name="results">Inspección existente de archivo/artefacto con publicación deshabilitada.</param>
/// <param name="versions">Comprobación pura de vigencia, independiente de flags OCR.</param>
/// <param name="limits">Presupuestos de consulta del servidor.</param>
public sealed class StorageProcessingTextQueryService(ICurrentUserService currentUser,
    IStorageProcessingReadAuthorizationRepository authorization, IStorageProcessingIdentityResolver identities,
    IStorageProcessingTextQueryRepository queries, IStorageProcessingIntentRepository intents,
    IStorageProcessingPolicyRepository policies, IStorageProcessingDispatchRepository dispatches,
    IStorageProcessingResultService results, IStorageProcessingTextVersionService versions,
    IOptions<StorageProcessingQueryOptions> limits) : IStorageProcessingTextQueryService
{
    private sealed class ContextoLectura
    {
        public required StorageProcessingIdentity Identity { get; init; }
        public long Actor { get; init; }
    }
    private sealed class PresupuestoLectura { public ulong Bytes; public long Chunks; }
    private sealed class LecturaDocumento
    {
        public required StorageProcessingIdentity Identity { get; init; }
        public required StorageProcessingIntent Intent { get; init; }
        public IReadOnlyList<StorageProcessingTextDiagnosticDto> Diagnostics { get; init; } = Array.Empty<StorageProcessingTextDiagnosticDto>();
        public string Availability { get; init; } = "pending";
        public IReadOnlyList<StorageProcessingQueryChunk> Chunks { get; init; } = Array.Empty<StorageProcessingQueryChunk>();
    }

    /// <summary>Autoriza, comprueba el conjunto, lee fragmentos y revalida antes de crear la página pública.</summary>
    /// <param name="documentId">Documento positivo dentro del gabinete.</param>
    /// <param name="request">Filtro de archivo y página acotados.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Estado real y texto de la versión exacta; no escribe jobs ni intenciones.</returns>
    public Task<StorageProcessingDocumentTextDto> ConsultarTextoDocumentoAsync(long documentId, StorageProcessingTextQueryDto request, CancellationToken cancellationToken = default)
    {
        ValidarSolicitud(request);
        if (documentId <= 0) throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_INVALID");
        return EjecutarConPresupuestoAsync(async (budget, token) =>
        {
            var context = await ResolverContextoAsync(request.Gabinete!, documentId, token);
            var candidates = await queries.ConsultarCandidatosAsync(context.Identity.Scope, context.Identity.Cabinet, documentId, 2, token);
            var candidate = candidates.SingleOrDefault();
            if (candidate is null)
            {
                var basis = await policies.GetAsync(context.Identity.Scope, "", token);
                var cabinet = await policies.GetAsync(context.Identity.Scope, context.Identity.Cabinet, token);
                var enabled = cabinet?.Mode == "enabled" || (cabinet?.Mode ?? "inherit") == "inherit" && basis?.Mode == "enabled";
                await AcreditarDocumentoAsync(context, documentId, token);
                return new StorageProcessingDocumentTextDto { Gabinete = context.Identity.Cabinet, DocumentId = documentId,
                    Availability = enabled ? "pending" : "excluded", Page = request.Page, PageSize = request.PageSize };
            }
            var read = await LeerDocumentoAsync(context, candidate, request.FileId, null, budget, token);
            await AcreditarDocumentoAsync(context, documentId, token);
            if (read.Availability is not ("pending" or "excluded" or "obsolete") && !await versions.VerificarVersionAsync(read.Identity, read.Intent, token))
                read = new() { Identity = read.Identity, Intent = read.Intent, Availability = "obsolete" };
            var offset = ((long)request.Page - 1) * request.PageSize;
            var page = offset > int.MaxValue ? [] : read.Chunks.Skip((int)offset).Take(request.PageSize).ToArray();
            return new StorageProcessingDocumentTextDto { Gabinete = context.Identity.Cabinet, DocumentId = documentId,
                Availability = read.Availability, Diagnostics = read.Diagnostics, ContentVersion = read.Intent.ContentVersion, ProfileVersion = read.Intent.ProfileVersion,
                ExtractorVersion = read.Intent.ExtractorVersion, Page = request.Page, PageSize = request.PageSize,
                Fragments = page.Select(chunk => new StorageProcessingTextFragmentDto { ReferenceKey = chunk.ReferenceKey,
                    LogicalFileId = chunk.LogicalFileId, PageNumber = chunk.PageNumber, Sequence = chunk.Sequence, Text = chunk.Text }).ToArray() };
        }, cancellationToken);
    }

    /// <summary>Construye todo el conjunto permitido dentro del presupuesto y solo entonces calcula total y página.</summary>
    /// <param name="request">Gabinete, literal y paginación.</param>
    /// <param name="cancellationToken">Cancelación de la petición.</param>
    /// <returns>Coincidencias vigentes y autorizadas, sin conteos ni snippets de documentos invisibles.</returns>
    public Task<StorageProcessingSearchPageDto> BuscarTextoGabineteAsync(StorageProcessingSearchQueryDto request, CancellationToken cancellationToken = default)
    {
        ValidarSolicitud(request);
        return EjecutarConPresupuestoAsync(async (budget, token) =>
        {
            var context = await ResolverContextoAsync(request.Gabinete!, request.DocumentId, token);
            var candidates = await queries.ConsultarCandidatosAsync(context.Identity.Scope, context.Identity.Cabinet, request.DocumentId, limits.Value.MaxDocuments + 1, token);
            if (candidates.Count > limits.Value.MaxDocuments) throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_BUDGET");
            var reads = new List<LecturaDocumento>();
            foreach (var candidate in candidates.OrderBy(value => value.DocumentId))
            {
                if (!await authorization.PuedeLeerDocumentoAsync(context.Actor, context.Identity.Cabinet, candidate.DocumentId, context.Identity.Scope.Alias, token)) continue;
                reads.Add(await LeerDocumentoAsync(context, candidate, null, request.Query!.Trim(), budget, token));
            }
            var allowed = new List<StorageProcessingSearchItemDto>();
            var diagnostics = new List<StorageProcessingTextDiagnosticDto>();
            foreach (var read in reads)
            {
                if (read.Availability is "pending" or "excluded" or "obsolete") continue;
                if (!await authorization.PuedeLeerDocumentoAsync(context.Actor, context.Identity.Cabinet, read.Identity.DocumentId, context.Identity.Scope.Alias, token)) continue;
                if (!await versions.VerificarVersionAsync(read.Identity, read.Intent, token)) continue;
                diagnostics.AddRange(read.Diagnostics);
                foreach (var chunk in read.Chunks)
                    allowed.Add(new() { Gabinete = read.Identity.Cabinet, DocumentId = read.Identity.DocumentId,
                        Availability = read.Availability, ContentVersion = read.Intent.ContentVersion!, ProfileVersion = read.Intent.ProfileVersion,
                        ExtractorVersion = read.Intent.ExtractorVersion, FragmentReference = chunk.ReferenceKey, LogicalFileId = chunk.LogicalFileId,
                        PageNumber = chunk.PageNumber, Snippet = CrearExtracto(chunk.Text, request.Query!.Trim()) });
            }
            // La última comprobación de gabinete detecta revocación mientras se reunían los candidatos.
            if (await authorization.ConsultarGabineteVisibleAsync(context.Identity.Scope.Alias, context.Actor, context.Identity.Cabinet, token) is null)
                throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE");
            var offset = ((long)request.Page - 1) * request.PageSize;
            return new StorageProcessingSearchPageDto { Page = request.Page, PageSize = request.PageSize, Total = allowed.Count, Diagnostics = diagnostics,
                Items = offset > int.MaxValue ? [] : allowed.Skip((int)offset).Take(request.PageSize).ToArray() };
        }, cancellationToken);
    }

    /// <summary>Resuelve alias y actor DocuArchi desde sesión y gabinete desde permisos/metadatos del servidor.</summary>
    /// <param name="cabinet">Gabinete solicitado, sin significado de permiso.</param>
    /// <param name="documentId">Documento opcional para una lectura directa.</param>
    /// <param name="token">Cancelación de la resolución.</param>
    /// <returns>Contexto acreditado; recurso invisible produce rechazo anti-enumeración.</returns>
    private async Task<ContextoLectura> ResolverContextoAsync(string cabinet, long? documentId, CancellationToken token)
    {
        var alias = currentUser.ResolveAliasOrThrow();
        if (!long.TryParse(currentUser.GetClaimValue("IdUsuarioDa"), out var actor) || actor <= 0)
            throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE");
        var canonical = await authorization.ConsultarGabineteVisibleAsync(alias, actor, cabinet, token)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE");
        var identity = await identities.ResolveAsync(alias, canonical, documentId ?? 1, token);
        var context = new ContextoLectura { Identity = identity, Actor = actor };
        if (documentId.HasValue) await AcreditarDocumentoAsync(context, documentId.Value, token);
        return context;
    }

    /// <summary>Revalida permiso y existencia del documento sin usar política OCR como autorización.</summary>
    /// <param name="context">Actor y base acreditados.</param>
    /// <param name="documentId">Documento público solicitado.</param>
    /// <param name="token">Cancelación de la lectura.</param>
    /// <returns>Tarea completada con acceso o rechazo controlado sin metadatos del documento.</returns>
    private async Task AcreditarDocumentoAsync(ContextoLectura context, long documentId, CancellationToken token)
    {
        if (!await authorization.PuedeLeerDocumentoAsync(context.Actor, context.Identity.Cabinet, documentId, context.Identity.Scope.Alias, token))
            throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE");
    }

    /// <summary>Inspecciona la versión y artefactos existentes con publicación deshabilitada y reúne fragmentos dentro del presupuesto.</summary>
    /// <param name="context">Contexto de gabinete acreditado.</param>
    /// <param name="candidate">Última intención candidata del documento.</param>
    /// <param name="fileId">Archivo opcional de lectura directa.</param>
    /// <param name="literal">Literal opcional para búsqueda SQL.</param>
    /// <param name="budget">Presupuesto acumulado de toda la petición.</param>
    /// <param name="token">Cancelación de datos y archivos.</param>
    /// <returns>Disponibilidad y fragmentos internos sin paginar públicamente.</returns>
    private async Task<LecturaDocumento> LeerDocumentoAsync(ContextoLectura context, StorageProcessingQueryCandidate candidate, long? fileId,
        string? literal, PresupuestoLectura budget, CancellationToken token)
    {
        var identity = new StorageProcessingIdentity(context.Identity.Scope, context.Identity.Cabinet, candidate.DocumentId);
        var row = await intents.GetAsync(identity, candidate.IntentId, token)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_DOCUMENT_NOT_VISIBLE");
        if (row.Status is "obsolete" or "cancelled") return new() { Identity = identity, Intent = row, Availability = "obsolete" };
        if (row.ManifestId is null || row.Status == "waiting_physical_confirmation") return new() { Identity = identity, Intent = row, Availability = row.Status == "failed" ? "failed" : "pending" };
        StorageProcessingAdmissionSnapshot snapshot;
        try { snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(row.PolicySnapshot) ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID"); }
        catch (JsonException error) { throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID", error); }
        if (snapshot.Files is null || snapshot.Policy is null) throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        foreach (var file in snapshot.Files)
        {
            if (file.SizeBytes > limits.Value.MaxVerificationBytes - budget.Bytes) throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_BUDGET");
            budget.Bytes += file.SizeBytes;
        }
        if (!await versions.VerificarVersionAsync(identity, row, token)) return new() { Identity = identity, Intent = row, Availability = "obsolete" };
        var claim = new StorageProcessingClaim(identity, row, snapshot.Policy, "authorized-text-reader", row.Revision, 0, 1, CanCreateJobs: false);
        var chunks = new List<StorageProcessingQueryChunk>(); var diagnostics = new List<StorageProcessingTextDiagnosticDto>(); var states = new List<string>(); var matchedFile = false; long after = 0;
        while (true)
        {
            var files = await dispatches.FilePageAsync(identity, row.Id, after, 100, token);
            if (files.Count == 0) break;
            foreach (var file in files.OrderBy(value => value.Ordinal))
            {
                var result = await results.InspectFileAsync(claim, file, false, token);
                states.Add(result.Availability);
                if (fileId.HasValue && fileId.Value != file.Id) continue;
                matchedFile = true;
                if (result.ErrorCode is not null) diagnostics.Add(ProyectarDiagnosticoArchivo(identity.DocumentId, result));
                if (result.Availability != "ready" || result.ArtifactId is null || result.Processor is null) continue;
                var total = await queries.ContarFragmentosAsync(identity, row.Id, file.Id, result.ArtifactId.Value, result.Processor, token);
                if (total > limits.Value.MaxChunks - budget.Chunks) throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_BUDGET");
                if (total == 0 && result.TextLength is not 0) states[^1] = "partial";
                budget.Chunks += total;
                var found = await queries.ConsultarFragmentosAsync(identity, row.Id, file.Id, result.ArtifactId.Value, result.Processor, literal, (int)total + 1, token);
                if (found.Count > total) throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_BUDGET");
                chunks.AddRange(found.OrderBy(value => value.Sequence).ThenBy(value => value.ChunkId));
            }
            after = files[^1].Id;
        }
        if (fileId.HasValue && !matchedFile) throw new StorageProcessingException("STORAGE_PROCESSING_FILE_NOT_FOUND");
        var ready = states.Count(state => state == "ready");
        var availability = row.Status == "failed" ? ready > 0 ? "partial" : states.Count > 0 && states.All(state => state == "unsupported") ? "unsupported" : "failed"
            : states.Count == 0 ? "pending" : ready == states.Count ? "ready"
            : states.Any(state => state == "processing") ? "processing" : states.Any(state => state == "pending") ? "pending"
            : ready > 0 || states.Any(state => state == "partial") ? "partial" : states.All(state => state == "unsupported") ? "unsupported" : "failed";
        return new() { Identity = identity, Intent = row, Availability = availability, Chunks = chunks, Diagnostics = diagnostics };
    }

    /// <summary>Aplica presupuestos de servidor y cancelación cooperativa sin convertir una cancelación del cliente en fallo interno.</summary>
    /// <typeparam name="T">DTO de resultado de la consulta.</typeparam>
    /// <param name="operation">Lectura autorizada que comparte el presupuesto completo.</param>
    /// <param name="cancellationToken">Cancelación externa de la petición.</param>
    /// <returns>Resultado completo o rechazo controlado por presupuesto, nunca una página parcial.</returns>
    private async Task<T> EjecutarConPresupuestoAsync<T>(Func<PresupuestoLectura, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        var settings = limits.Value;
        if (settings.MaxDocuments is < 1 or > 999 || settings.MaxChunks is < 1 or > 10000
            || settings.MaxVerificationBytes == 0 || settings.TimeoutSeconds is < 1 or > 120)
            throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_CONFIGURATION_INVALID");
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        stop.CancelAfter(TimeSpan.FromSeconds(settings.TimeoutSeconds));
        try { return await operation(new(), stop.Token); }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested && stop.IsCancellationRequested)
        { throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_BUDGET", error); }
    }

    /// <summary>Valida DTOs también al invocar el caso de uso fuera de MVC.</summary>
    /// <param name="request">Petición pública con atributos y validaciones de combinación.</param>
    private static void ValidarSolicitud(object request)
    {
        if (request is null || !Validator.TryValidateObject(request, new ValidationContext(request), [], true))
            throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_INVALID");
    }

    /// <summary>Recorta alrededor de la coincidencia sin devolver texto fuera del límite público.</summary>
    /// <param name="text">Fragmento ya autorizado y vigente.</param>
    /// <param name="literal">Literal consultado.</param>
    /// <returns>Extracto de hasta 320 caracteres; el collation SQL sigue gobernando coincidencias.</returns>
    private static string CrearExtracto(string text, string literal)
    {
        var index = text.IndexOf(literal, StringComparison.OrdinalIgnoreCase);
        var start = index < 0 ? 0 : Math.Max(0, index - 80);
        return text.Substring(start, Math.Min(320, text.Length - start));
    }

    /// <summary>Proyecta únicamente causas reconocidas del procesador y preserva desconocido como null.</summary>
    /// <param name="documentId">Documento autorizado y vigente de la extracción.</param>
    /// <param name="file">Inspección interna del archivo, sin mensajes crudos del proveedor.</param>
    /// <returns>Diagnóstico seguro que distingue error de extracción y cero coincidencias.</returns>
    private static StorageProcessingTextDiagnosticDto ProyectarDiagnosticoArchivo(long documentId, StorageProcessingFileResult file)
    {
        var detail = file.ProcessorErrorCode switch
        {
            "CTX_HIST_OCR_TIMEOUT" or "OCR_TIMEOUT" or "OCR_JOB_TIMEOUT" or "OCR_PROCESSING_TIMEOUT" => "La extracción OCR agotó su tiempo de ejecución.",
            "CTX_HIST_OCR_ENGINE_NOT_FOUND" => "El motor OCR configurado no está disponible.",
            "CTX_HIST_OCR_PDF_PROVIDER_REQUIRED" => "El proveedor configurado no permite extraer este PDF.",
            "OFFICE_TIMEOUT" or "OFFICE_JOB_TIMEOUT" or "OFFICE_CONVERSION_TIMEOUT" or "OFFICE_PROVIDER_TIMEOUT" or "OFFICE_WORKER_TIMEOUT" => "La extracción Office agotó su tiempo de ejecución.",
            _ => null
        };
        var code = file.ErrorCode is "STORAGE_PROCESSING_ARTIFACT_MISSING" or "STORAGE_PROCESSING_PROCESSOR_JOB_MISSING" or "STORAGE_PROCESSING_DISPATCH_JOB_MISSING"
            ? file.ErrorCode : "STORAGE_PROCESSING_EXTRACTION_FAILED";
        return new() { DocumentId = documentId, LogicalFileId = file.LogicalFileId, Code = code,
            UserMessage = code == "STORAGE_PROCESSING_ARTIFACT_MISSING" ? "El texto extraído no está disponible. Contacta al administrador con el identificador de solicitud."
                : "La extracción de este archivo no produjo texto disponible. Revisa el diagnóstico antes de solicitar recuperación.",
            TechnicalCode = detail is null ? null : file.ProcessorErrorCode,
            TechnicalDetail = detail is null ? null : MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors.StorageErrorResponseFactory.Sanitize(detail) };
    }
}
