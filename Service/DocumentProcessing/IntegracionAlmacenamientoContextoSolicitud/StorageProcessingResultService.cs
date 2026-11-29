using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.Core;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingResultService
{
    Task<StorageProcessingDocumentResult> InspectDocumentAsync(StorageProcessingIdentity identity, long intentId, CancellationToken token = default);
    Task<StorageProcessingFileResult> InspectFileAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file, bool publishLinks = true, CancellationToken token = default);
    Task<StorageProcessingFragmentPage> ReadChunksAsync(StorageProcessingIdentity identity, long intentId, long fileId, int page, int pageSize, CancellationToken token = default);
}

public sealed class StorageProcessingResultService(IStorageProcessingDispatchRepository dispatches,
    IStorageProcessingIntentRepository intents, IStorageProcessingExtractionLinkRepository links,
    IDocumentProcessingRepository jobs, IOcrJobRepository ocrJobs, IOfficeJobRepository officeJobs,
    IOcrArtifactRepository ocrArtifacts, IOfficeArtifactRepository officeArtifacts,
    IOcrArtifactReflectionService ocrReflection, IOfficeArtifactReflectionService officeReflection,
    IDocumentProcessingOcrTextReadService ocrReader, IStorageProcessingResultRepository resultRepository,
    IStorageProcessingAdmissionService admission, IStorageProcessingFileSourceResolver sources,
    IStoragePathResolver paths, IOptions<RespuestaHistoricalOcrOptions> ocrOptions,
    IOptions<RespuestaHistoricalOfficeExtractionOptions> officeOptions, IOptions<StorageProcessingOptions>? integration = null) : IStorageProcessingResultService
{
    public async Task<StorageProcessingDocumentResult> InspectDocumentAsync(StorageProcessingIdentity identity, long intentId, CancellationToken token = default)
    {
        var intent = await intents.GetAsync(identity, intentId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(intent.PolicySnapshot)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        var claim = new StorageProcessingClaim(identity, intent, snapshot.Policy, "reader", intent.Revision, 0, 1);
        var files = new List<StorageProcessingFileResult>(); var after = 0L;
        while (true) {
            var page = await dispatches.FilePageAsync(identity, intentId, after, 100, token);
            if (page.Count == 0) break;
            foreach (var file in page) files.Add(await InspectFileAsync(claim, file, false, token));
            after = page[^1].Id;
        }
        var ready = files.Count(f => f.Availability == "ready");
        var pending = files.Count(f => f.Availability is "pending" or "processing");
        var unsupported = files.Count(f => f.Availability == "unsupported");
        var failed = files.Count - ready - pending - unsupported;
        var state = intent.Status is "obsolete" or "cancelled" ? "obsolete"
            : files.Count == 0 ? "pending" : ready == files.Count ? "ready"
            : pending > 0 ? files.Any(f => f.Availability == "processing") ? "processing" : "pending"
            : ready > 0 ? "partial" : unsupported == files.Count ? "unsupported" : "failed";
        if (state != "obsolete") {
            try { await sources.VerifySetAsync(claim, token); }
            catch (StorageProcessingException error) when (error.Code is "STORAGE_PROCESSING_PHYSICAL_CHANGED" or "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE") { state = "obsolete"; }
            foreach (var file in files.Where(f => f.Availability == "ready" && f.DocprocJobId.HasValue))
                if (!await admission.IsCurrentAsync(identity.Scope.Alias, identity.Cabinet, identity.DocumentId, file.DocprocJobId!.Value, token)) { state = "obsolete"; break; }
        }
        return new(state, files.Count, ready, pending, failed, unsupported, files);
    }

    /// <summary>Inspecciona archivo, job hijo y artefacto, conservando la causa del hijo sin escrituras cuando publishLinks es false.</summary>
    /// <param name="claim">Identidad y manifiesto acreditados por el llamador.</param>
    /// <param name="file">Archivo del manifiesto que se consulta.</param>
    /// <param name="publishLinks">True permite reconciliar enlaces existentes; false es lectura pura.</param>
    /// <param name="token">Cancelación de datos y verificación de artefactos.</param>
    /// <returns>Disponibilidad y causa interna estructurada; no publica excepciones ni mensajes del proveedor.</returns>
    /// <remarks>InspectFileAsync conserva el contrato usado por el dispatcher y consumidores existentes.</remarks>
    public async Task<StorageProcessingFileResult> InspectFileAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file,
        bool publishLinks = true, CancellationToken token = default)
    {
        StorageProcessingFileResult Result(string state, StorageProcessingDispatch? dispatch = null, long? artifact = null,
            int? length = null, decimal? confidence = null, string? code = null) =>
            new(file.Id, file.LogicalFileId, state, dispatch?.DocprocJobId, dispatch?.ProcessorType, artifact, length, confidence, code);
        var dispatch = await dispatches.GetAsync(claim.Identity, claim.Intent.Id, file.Id, token);
        if (dispatch?.DocprocJobId is null) return Result("pending");
        var parent = await jobs.GetJobAsync(dispatch.DocprocJobId.Value, claim.Identity.Scope.Alias);
        if (parent is null) return Result("failed", dispatch, code: "STORAGE_PROCESSING_DISPATCH_JOB_MISSING");
        var sameBase=string.Equals(parent.StoredAlias,claim.Identity.Scope.Alias,StringComparison.OrdinalIgnoreCase);
        if(!sameBase && parent.StoredAlias is not null && integration is not null && integration.Value.BaseScopes.TryGetValue(parent.StoredAlias,out var recordedScope))
            sameBase=string.Equals(recordedScope,claim.Identity.Scope.ScopeKey,StringComparison.Ordinal);
        if (parent.StoredGabinete != claim.Identity.Cabinet || parent.StoredIdDocumento != claim.Identity.DocumentId || !sameBase)
            throw new StorageProcessingException("STORAGE_PROCESSING_JOB_IDENTITY_MISMATCH");
        if (publishLinks) await links.LinkClaimAsync(claim, file.Id, parent.Id, null, token);
        string state; string? processorError = null; int? length = null; decimal? confidence = null; long? artifactId = null;
        if (dispatch.OcrJobId.HasValue) {
            var child = await ocrJobs.GetByIdAsync(dispatch.OcrJobId.Value, claim.Identity.Scope.Alias);
            if (child is null) return Result("failed", dispatch, code: "STORAGE_PROCESSING_PROCESSOR_JOB_MISSING");
            processorError = child.ErrorCode;
            state = OcrProcessorStatusMapper.ToDocumentProcessingStatus(child.Status); length = child.TextLength; confidence = child.MeanConfidence;
            if (state is "ready" or "low_quality") {
                var artifact = (await ocrArtifacts.ListByJobAsync(child.Id, claim.Identity.Scope.Alias)).FirstOrDefault(a => a.ArtifactType == "plain_text");
                if (artifact is null || !await ArtifactAvailable(artifact.RelativePath, artifact.ArtifactPath, artifact.ArtifactHash, true, token))
                    return Result("partial", dispatch, length: length, confidence: confidence, code: "STORAGE_PROCESSING_ARTIFACT_MISSING");
                artifactId = artifact.Id;
                if (publishLinks) await ocrReflection.ReflectAsync(parent.Id, child.Id, claim.Identity.Scope.Alias, "storage-worker", token);
            }
        }
        else if (dispatch.OfficeJobId.HasValue) {
            var child = await officeJobs.GetByIdAsync(dispatch.OfficeJobId.Value, claim.Identity.Scope.Alias);
            if (child is null) return Result("failed", dispatch, code: "STORAGE_PROCESSING_PROCESSOR_JOB_MISSING");
            processorError = child.ErrorCode;
            state = OfficeProcessorStatusMapper.ToDocumentProcessingStatus(child.Status); length = child.TextLength;
            if (state is "ready" or "low_quality") {
                var artifact = (await officeArtifacts.ListByJobAsync(child.Id, claim.Identity.Scope.Alias)).FirstOrDefault(a => a.ArtifactType == "plain_text");
                if (artifact is null || !await ArtifactAvailable(artifact.RelativePath, artifact.ArtifactPath, artifact.ArtifactHash, false, token))
                    return Result("partial", dispatch, length: length, code: "STORAGE_PROCESSING_ARTIFACT_MISSING");
                artifactId = artifact.Id;
                if (publishLinks) await officeReflection.ReflectAsync(parent.Id, child.Id, claim.Identity.Scope.Alias, "storage-worker", token);
            }
        }
        else state = "unsupported";
        if (publishLinks && state is "ready" or "low_quality") {
            var reflected = (await jobs.ListArtifactsAsync(parent.Id, claim.Identity.Scope.Alias))
                .FirstOrDefault(a => a.ProcessorArtifactId == artifactId && a.ArtifactType == "plain_text");
            if (reflected is null) return Result("partial", dispatch, artifactId, length, confidence, "STORAGE_PROCESSING_REFLECTION_PENDING");
            await links.LinkClaimAsync(claim, file.Id, parent.Id, reflected.Id, token);
        }
        // Repair the durable parent projection after a crash between processor
        // completion and coordinator reflection, including failed child results.
        if (publishLinks && state != parent.Status && state is not ("queued" or "processing" or "retry_pending")) {
            if (state is "ready" or "low_quality") {
                var updated = await jobs.CompleteJobAsync(new() { Id = parent.Id, ProcessorType = parent.ProcessorType,
                    ProcessorJobId = parent.ProcessorJobId, Status = state, FinishedAt = DateTime.UtcNow }, claim.Identity.Scope.Alias, "storage-worker");
                if (!updated) throw new StorageProcessingException("STORAGE_PROCESSING_PARENT_RECONCILIATION_FAILED");
            }
            else await jobs.FailJobAsync(parent.Id, state, "DOCPROC_PROCESSOR_FAILED", "El procesamiento no produjo un resultado disponible.", claim.Identity.Scope.Alias, "storage-worker");
        }
        var availability = state is "ready" or "low_quality" ? "ready" : state is "queued" or "processing" or "retry_pending" ? "processing" : state;
        return Result(availability, dispatch, artifactId, length, confidence, availability is "failed" or "cancelled" ? "STORAGE_PROCESSING_EXTRACTION_FAILED" : null)
            with { ProcessorErrorCode = availability is "failed" or "cancelled" ? processorError : null };
    }

    public async Task<StorageProcessingFragmentPage> ReadChunksAsync(StorageProcessingIdentity identity, long intentId, long fileId, int page, int pageSize, CancellationToken token = default)
    {
        if (page is < 1 or > 10000 || pageSize is < 1 or > 200) throw new StorageProcessingException("STORAGE_PROCESSING_PAGE_INVALID");
        var intent = await intents.GetAsync(identity, intentId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(intent.PolicySnapshot)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        var claim = new StorageProcessingClaim(identity, intent, snapshot.Policy, "reader", intent.Revision, 0, 1);
        var files = await dispatches.FilePageAsync(identity, intentId, Math.Max(0, fileId - 1), 1, token);
        var file = files.SingleOrDefault(f => f.Id == fileId) ?? throw new StorageProcessingException("STORAGE_PROCESSING_FILE_NOT_FOUND");
        var result = await InspectFileAsync(claim, file, false, token);
        if (result.Availability != "ready" || !result.DocprocJobId.HasValue || !result.ArtifactId.HasValue)
            return new(result.Availability, page, pageSize, [], result.ErrorCode);
        if (!await admission.IsCurrentAsync(identity.Scope.Alias, identity.Cabinet, identity.DocumentId, result.DocprocJobId.Value, token))
            return new("obsolete", page, pageSize, [], "STORAGE_PROCESSING_CONTENT_NOT_CURRENT");
        await sources.VerifySetAsync(claim, token);
        var dispatch = (await dispatches.GetAsync(identity, intentId, fileId, token))!;
        var fragments = new List<StorageProcessingFragment>();
        void Add(long chunkId, int sequence, int? number, string text, string? hash, long artifact) {
            var reference = StorageProcessingCanonicalIdentity.Encode("storage-fragment-v1", dispatch.DispatchKey,
                StorageProcessingCanonicalIdentity.Number(artifact), StorageProcessingCanonicalIdentity.Number(chunkId), hash).Digest;
            fragments.Add(new(reference, file.LogicalFileId, result.DocprocJobId.Value, result.Processor!, artifact, chunkId, sequence, number, text, hash));
        }
        if (dispatch.OcrJobId.HasValue) {
            var chunks = await ocrReader.GetChunksAsync(new() { DocprocJobId = result.DocprocJobId.Value, OcrJobId = dispatch.OcrJobId.Value,
                DefaultDbAlias = identity.Scope.Alias, Page = page, PageSize = pageSize }, token);
            if (!chunks.Success) return new("partial", page, pageSize, [], "STORAGE_PROCESSING_CHUNKS_UNAVAILABLE");
            foreach (var chunk in chunks.Chunks) Add(chunk.Id, chunk.ChunkIndex, chunk.PageNumber, chunk.ChunkText, chunk.ChunkHash, result.ArtifactId.Value);
        }
        else {
            var chunks = await resultRepository.OfficePageAsync(identity, intentId, fileId, page, pageSize, token);
            foreach (var chunk in chunks) {
                if (chunk.ArtifactId != result.ArtifactId.Value) throw new StorageProcessingException("STORAGE_PROCESSING_ARTIFACT_MISMATCH");
                Add(chunk.Id, chunk.ChunkIndex, chunk.PageNumber, chunk.ChunkText, chunk.ChunkHash, chunk.ArtifactId);
            }
        }
        await sources.VerifySetAsync(claim, token);
        if (!await admission.IsCurrentAsync(identity.Scope.Alias, identity.Cabinet, identity.DocumentId, result.DocprocJobId.Value, token))
            return new("obsolete", page, pageSize, [], "STORAGE_PROCESSING_CONTENT_NOT_CURRENT");
        return new("ready", page, pageSize, fragments);
    }

    private async Task<bool> ArtifactAvailable(string? relative, string oldPath, string? hash, bool ocr, CancellationToken token)
    {
        var configured = ocr
            ? (!string.IsNullOrWhiteSpace(ocrOptions.Value.ArtifactStorage.RootPath) ? ocrOptions.Value.ArtifactStorage.RootPath : ocrOptions.Value.ArtifactsRootPath)
            : (!string.IsNullOrWhiteSpace(officeOptions.Value.ArtifactStorage.RootPath) ? officeOptions.Value.ArtifactStorage.RootPath : officeOptions.Value.ArtifactsRoot);
        var root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "DocumentProcessing", ocr ? "OcrArtifacts" : "OfficeArtifacts") : Path.GetFullPath(configured);
        relative = string.IsNullOrWhiteSpace(relative) ? Path.GetFileName(oldPath) : relative;
        if (string.IsNullOrWhiteSpace(relative)) return false;
        var path = paths.ResolveSafePath(root, relative);
        if (!File.Exists(path)) return false;
        StorageProcessingFileSourceResolver.RequireNoReparse(root, path);
        if (hash is null) return true;
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)) == StorageProcessingCanonicalIdentity.Hash(hash);
    }
}
