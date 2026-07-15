using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Adapters;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Persistence;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction
{
    public interface IRespuestaHistoricalDocumentExtractionService
    {
        Task<AppResponses<RespuestaHistoricalDocumentExtractionBatchResult>> RunBatchAsync(
            RespuestaHistoricalDocumentExtractionOptions options);
    }

    public sealed class RespuestaHistoricalDocumentExtractionService : IRespuestaHistoricalDocumentExtractionService
    {
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalContextEventRepository _eventRepository;
        private readonly IRespuestaHistoricalIndexOperationRepository _operationRepository;
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IStoragePathResolver _pathResolver;
        private readonly IRespuestaHistoricalOfficeTextExtractor _officeTextExtractor;
        private readonly IRespuestaHistoricalOcrEngine _ocrEngine;
        private readonly IRespuestaHistoricalDocumentProcessingAdapter? _documentProcessingAdapter;
        private readonly RespuestaHistoricalDocumentProcessingRequestFactory? _documentProcessingRequestFactory;
        private readonly IRespuestaHistoricalDocumentProcessingPersistenceService? _documentProcessingPersistenceService;
        private readonly ILogger<RespuestaHistoricalDocumentExtractionService> _logger;

        public RespuestaHistoricalDocumentExtractionService(
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalContextEventRepository eventRepository,
            IRespuestaHistoricalIndexOperationRepository operationRepository,
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IStoragePathResolver pathResolver,
            IRespuestaHistoricalOfficeTextExtractor officeTextExtractor,
            IRespuestaHistoricalOcrEngine ocrEngine,
            ILogger<RespuestaHistoricalDocumentExtractionService> logger,
            IRespuestaHistoricalDocumentProcessingAdapter? documentProcessingAdapter = null,
            RespuestaHistoricalDocumentProcessingRequestFactory? documentProcessingRequestFactory = null,
            IRespuestaHistoricalDocumentProcessingPersistenceService? documentProcessingPersistenceService = null)
        {
            _documentIndexRepository = documentIndexRepository;
            _eventRepository = eventRepository;
            _operationRepository = operationRepository;
            _locationRepository = locationRepository;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _pathResolver = pathResolver;
            _officeTextExtractor = officeTextExtractor;
            _ocrEngine = ocrEngine;
            _documentProcessingAdapter = documentProcessingAdapter;
            _documentProcessingRequestFactory = documentProcessingRequestFactory;
            _documentProcessingPersistenceService = documentProcessingPersistenceService;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalDocumentExtractionBatchResult>> RunBatchAsync(
            RespuestaHistoricalDocumentExtractionOptions options)
        {
            var validation = ValidateOptions(options);
            if (!validation.success)
            {
                return validation;
            }

            NormalizeOptions(options);
            var sw = Stopwatch.StartNew();
            var result = new RespuestaHistoricalDocumentExtractionBatchResult
            {
                OperationId = options.OperationId,
                BatchId = $"{options.OperationId}:{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                RequestedCount = options.Documents.Count,
                MetaStatus = "running"
            };

            try
            {
                if (!options.DryRun)
                {
                    await InsertOperationAsync(options);
                }

                var references = options.Documents
                    .Select(x => x.StableSourceId?.Trim())
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(options.BatchSize)
                    .ToList();

                foreach (var stableSourceId in references)
                {
                    var item = await ProcessDocumentAsync(stableSourceId!, options);
                    result.Items.Add(item);
                    result.ProcessedCount++;
                    CountStatus(result, item.ExtractionStatus);
                }

                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = result.FailedCount > 0
                    ? (result.ReadyCount + result.PendingOcrCount + result.UnsupportedCount + result.SkippedCount > 0 ? "partial" : "failed")
                    : result.ProcessedCount == 0 ? "empty" : "success";

                _logger.LogInformation(
                    "RespuestaHistoricalDocumentExtraction batch completed batchId={BatchId} operationId={OperationId} requestId={RequestId} processed={Processed} ready={Ready} pendingOcr={PendingOcr} unsupported={Unsupported} failed={Failed} skipped={Skipped} durationMs={DurationMs} metaStatus={MetaStatus}",
                    result.BatchId,
                    result.OperationId,
                    options.RequestId,
                    result.ProcessedCount,
                    result.ReadyCount,
                    result.PendingOcrCount,
                    result.UnsupportedCount,
                    result.FailedCount,
                    result.SkippedCount,
                    result.DurationMs,
                    result.MetaStatus);

                return Success(result, "OK", options.RequestId);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = "failed";
                return Failure(result, "CTX_HIST_DOC_EXTRACTION_UNEXPECTED", options.RequestId, Sanitize(ex.Message));
            }
        }

        private async Task<RespuestaHistoricalDocumentExtractionItemResult> ProcessDocumentAsync(
            string stableSourceId,
            RespuestaHistoricalDocumentExtractionOptions options)
        {
            var sw = Stopwatch.StartNew();
            RespuestaHistoricalDocumentIndexRecord? record = null;
            try
            {
                var existing = await _documentIndexRepository.GetByStableSourceIdAsync(stableSourceId, options.DefaultDbAlias, options.RequestId);
                if (!existing.success)
                {
                    return BuildItem(stableSourceId, null, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_INDEX_QUERY_FAILED", sw);
                }

                record = existing.data?.FirstOrDefault();
                if (record == null)
                {
                    return BuildItem(stableSourceId, null, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_NOT_INDEXED", sw);
                }

                if (!options.Force
                    && string.Equals(record.extraction_status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(record.content_hash))
                {
                    return BuildItem(stableSourceId, record, RespuestaHistoricalDocumentExtractionStatuses.Skipped, null, sw);
                }

                var location = await _locationRepository.GetLocationByIdAsync(record.gabinete, record.id_documento, options.DefaultDbAlias);
                if (location == null || location.Disco <= 0 || location.Carpeta <= 0 || location.Paginas < 0)
                {
                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_METADATA_INVALID", "Metadata documental incompleta", null, [], 0, sw);
                }

                var resolution = await ResolveDocumentFileAsync(record, location, options);
                if (!resolution.Success)
                {
                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Failed, resolution.ErrorCode, resolution.ErrorMessage, null, [], location.Paginas, sw);
                }

                var fileInfo = new FileInfo(resolution.FilePath!);
                if (fileInfo.Length > options.MaxFileBytes)
                {
                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_TOO_LARGE", "Documento excede el tamaño maximo permitido", null, [], location.Paginas, sw);
                }

                var extension = Path.GetExtension(resolution.FilePath!).ToLowerInvariant();
                var hash = ComputeHash(resolution.FilePath!);
                if (_documentProcessingAdapter != null && _documentProcessingRequestFactory != null)
                {
                    var docprocRequest = _documentProcessingRequestFactory.FromDocumentIndex(record, options, sourceKind: record.source_type);
                    var docproc = await _documentProcessingAdapter.ProcessAsync(docprocRequest);
                    if (_documentProcessingPersistenceService != null
                        && string.Equals(docproc.NormalizedStatus, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                        && !string.IsNullOrWhiteSpace(docproc.ExtractedText))
                    {
                        return await PersistDocumentProcessingResultAsync(record, options, docproc, sw, extension);
                    }

                    return await PersistTerminalAsync(
                        record,
                        options,
                        docproc.NormalizedStatus,
                        docproc.ErrorCode,
                        docproc.UserMessage,
                        hash,
                        [],
                        location.Paginas,
                        sw,
                        extension,
                        0,
                        null,
                        docproc);
                }

                if (IsImageExtension(extension))
                {
                    if (options.IncludeOcr)
                    {
                        return await ExecuteOcrAndPersistAsync(record, options, resolution.FilePath!, hash, location.Paginas, sw, extension);
                    }

                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.PendingOcr, null, null, hash, [], location.Paginas, sw, extension);
                }

                if (IsUnsupportedExtension(extension))
                {
                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Unsupported, "CTX_HIST_DOC_UNSUPPORTED_EXTENSION", "Extension no soportada para extraccion textual", hash, [], location.Paginas, sw, extension);
                }

                var extraction = await ExtractTextAsync(resolution.FilePath!, extension, record, options);
                if (!extraction.Success)
                {
                    return await PersistTerminalAsync(
                        record,
                        options,
                        extraction.TerminalStatus ?? RespuestaHistoricalDocumentExtractionStatuses.Failed,
                        extraction.ErrorCode,
                        extraction.ErrorMessage,
                        hash,
                        [],
                        location.Paginas,
                        sw,
                        extension);
                }

                var quality = EvaluateTextQuality(extraction.Text);
                if (!quality.IsUsable)
                {
                    if (options.IncludeOcr)
                    {
                        return await ExecuteOcrAndPersistAsync(record, options, resolution.FilePath!, hash, extraction.PageCount ?? location.Paginas, sw, extension);
                    }

                    return await PersistTerminalAsync(
                        record,
                        options,
                        RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                        "CTX_HIST_DOC_LOW_TEXT_QUALITY",
                        quality.Message,
                        hash,
                        [],
                        extraction.PageCount ?? location.Paginas,
                        sw,
                        extension,
                        extraction.Text.Length);
                }

                var fragments = BuildFragments(stableSourceId, extraction.Text, options.FragmentMaxChars, options.MaxFragments);
                return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Ready, null, null, hash, fragments, extraction.PageCount ?? location.Paginas, sw, extension, extraction.Text.Length);
            }
            catch (Exception ex)
            {
                if (record != null)
                {
                    return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_EXTRACTION_FAILED", Sanitize(ex.Message), null, [], 0, sw);
                }

                return BuildItem(stableSourceId, null, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_EXTRACTION_FAILED", sw);
            }
        }

        private async Task<RespuestaHistoricalDocumentExtractionItemResult> ExecuteOcrAndPersistAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options,
            string filePath,
            string contentHash,
            int? pageCount,
            Stopwatch sw,
            string extension)
        {
            if (!options.DryRun)
            {
                await InsertOcrEventAsync(options, record, "ocr_started", null, null, null);
            }

            var ocr = await _ocrEngine.ExtractAsync(new RespuestaHistoricalOcrRequest
            {
                FilePath = filePath,
                Extension = extension,
                OperationId = options.OperationId,
                RequestId = options.RequestId,
                OcrProvider = options.OcrProvider,
                StableSourceId = record.stable_source_id,
                DocumentContextId = record.id,
                IdDocumento = record.id_documento,
                Gabinete = record.gabinete,
                MaxChars = options.MaxExtractedChars
            });

            if (!ocr.Success)
            {
                if (!options.DryRun)
                {
                    await InsertOcrEventAsync(options, record, "ocr_pending", ocr.ErrorCode, ocr.ErrorMessage, ocr);
                }

                return await PersistTerminalAsync(
                    record,
                    options,
                    RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                    ocr.ErrorCode ?? "CTX_HIST_OCR_FAILED",
                    ocr.ErrorMessage ?? "OCR no produjo texto util",
                    contentHash,
                    [],
                    pageCount,
                    sw,
                    extension,
                    0,
                    ocr);
            }

            var normalized = SanitizeExtractedText(ocr.Text, options.MaxExtractedChars);
            var quality = EvaluateTextQuality(normalized);
            if (!quality.IsUsable)
            {
                if (!options.DryRun)
                {
                    await InsertOcrEventAsync(options, record, "ocr_low_quality", "CTX_HIST_OCR_LOW_CONFIDENCE", quality.Message, ocr);
                }

                return await PersistTerminalAsync(
                    record,
                    options,
                    RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                    "CTX_HIST_OCR_LOW_CONFIDENCE",
                    quality.Message,
                    contentHash,
                    [],
                    pageCount,
                    sw,
                    extension,
                    normalized.Length,
                    ocr);
            }

            var fragments = BuildFragments(record.stable_source_id, normalized, options.FragmentMaxChars, options.MaxFragments);
            if (!options.DryRun)
            {
                await InsertOcrEventAsync(options, record, "ocr_ready", null, null, ocr);
            }

            return await PersistTerminalAsync(record, options, RespuestaHistoricalDocumentExtractionStatuses.Ready, null, null, contentHash, fragments, pageCount, sw, extension, normalized.Length, ocr);
        }

        private async Task<RespuestaHistoricalDocumentExtractionItemResult> PersistTerminalAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options,
            string status,
            string? errorCode,
            string? errorMessage,
            string? contentHash,
            List<RespuestaHistoricalDocumentExtractionFragment> fragments,
            int? pageCount,
            Stopwatch sw,
            string? extension = null,
            int extractedChars = 0,
            RespuestaHistoricalOcrResult? ocr = null,
            RespuestaHistoricalDocumentProcessingResult? documentProcessing = null)
        {
            var sanitizedError = Sanitize(errorMessage);
            if (!options.DryRun)
            {
                if (ShouldClearFragments(status, fragments, record))
                {
                    var clearResult = await ClearFragmentsAsync(record, options);
                    if (!clearResult.success)
                    {
                        return BuildItem(record.stable_source_id, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_FRAGMENT_CLEAR_FAILED", sw, extension);
                    }
                }

                var metadata = new
                {
                    extension,
                    extracted_chars = extractedChars,
                    max_file_bytes = options.MaxFileBytes,
                    max_extracted_chars = options.MaxExtractedChars,
                    ocr = ocr == null
                        ? null
                        : new
                        {
                            attempted = true,
                            provider = ocr.Provider,
                            languages = ocr.Languages,
                            mean_confidence = ocr.MeanConfidence,
                            duration_ms = ocr.DurationMs,
                            success = ocr.Success
                        },
                    document_processing = documentProcessing == null
                        ? null
                        : new
                        {
                            id_respuesta_radicado = documentProcessing.IdRespuestaRadicado,
                            id_anexo_respuesta = documentProcessing.IdAnexoRespuesta,
                            stable_source_id = documentProcessing.StableSourceId,
                            docproc_job_id = documentProcessing.DocprocJobId,
                            processor_type = documentProcessing.ProcessorType,
                            processor_job_id = documentProcessing.ProcessorJobId,
                            operation_id = options.OperationId,
                            normalized_status = documentProcessing.NormalizedStatus,
                            original_status = documentProcessing.OriginalStatus,
                            error_code = documentProcessing.ErrorCode,
                            success = documentProcessing.Success,
                            artifacts = documentProcessing.Artifacts.Select(x => new
                            {
                                docproc_artifact_id = x.DocprocArtifactId,
                                artifact_type = x.ArtifactType,
                                logical_ref = x.LogicalRef,
                                artifact_hash = x.ArtifactHash,
                                size_bytes = x.SizeBytes
                            }).ToList()
                        }
                };

                var updateResult = await _documentIndexRepository.UpdateExtractionAsync(new RespuestaHistoricalDocumentIndexRecord
                {
                    stable_source_id = record.stable_source_id,
                    content_hash = contentHash,
                    extraction_status = status,
                    extraction_error_code = errorCode,
                    extraction_error_message = sanitizedError,
                    extension = extension,
                    summary_text = fragments.Count == 0 ? null : BuildSummary(fragments),
                    fragments_json = fragments.Count == 0 ? null : JsonSerializer.Serialize(fragments, JsonOptions),
                    metadata_json = JsonSerializer.Serialize(metadata, JsonOptions),
                    page_count = pageCount,
                    fragment_count = fragments.Count,
                    last_attempt_at = DateTime.UtcNow,
                    version = record.version <= 0 ? 1 : record.version + 1
                }, options.DefaultDbAlias, options.RequestId);

                if (!updateResult.success)
                {
                    return BuildItem(record.stable_source_id, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_INDEX_UPDATE_FAILED", sw, extension);
                }

                if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                    && record.id > 0
                    && fragments.Count > 0
                    && (options.Force || record.fragment_count.GetValueOrDefault() == 0))
                {
                    var fragmentsResult = await PersistFragmentsAsync(record, options, fragments, extension, ocr);
                    if (!fragmentsResult.success)
                    {
                        var fragmentErrorMessage = Sanitize(fragmentsResult.message ?? "No fue posible persistir fragmentos documentales");
                        await _documentIndexRepository.UpdateExtractionAsync(new RespuestaHistoricalDocumentIndexRecord
                        {
                            stable_source_id = record.stable_source_id,
                            extraction_status = RespuestaHistoricalDocumentExtractionStatuses.Failed,
                            extraction_error_code = "CTX_HIST_DOC_FRAGMENT_PERSIST_FAILED",
                            extraction_error_message = fragmentErrorMessage,
                            fragment_count = 0,
                            last_attempt_at = DateTime.UtcNow,
                            version = record.version <= 0 ? 1 : record.version + 1
                        }, options.DefaultDbAlias, options.RequestId);

                        await InsertEventAsync(options, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_FRAGMENT_PERSIST_FAILED", fragmentErrorMessage);
                        return BuildItem(record.stable_source_id, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_FRAGMENT_PERSIST_FAILED", sw, extension);
                    }
                }

                await InsertEventAsync(options, record, status, errorCode, sanitizedError);
            }

            return BuildItem(record.stable_source_id, record, status, errorCode, sw, extension, fragments.Count, extractedChars, ocr);
        }

        private async Task<RespuestaHistoricalDocumentExtractionItemResult> PersistDocumentProcessingResultAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options,
            RespuestaHistoricalDocumentProcessingResult documentProcessing,
            Stopwatch sw,
            string? extension)
        {
            if (_documentProcessingPersistenceService == null)
            {
                return BuildItem(record.stable_source_id, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOCPROC_PERSISTENCE_UNAVAILABLE", sw, extension);
            }

            var result = await _documentProcessingPersistenceService.PersistAsync(
                new RespuestaHistoricalDocumentProcessingPersistenceRequest
                {
                    IdRespuestaRadicado = record.id_respuesta_radicado.GetValueOrDefault(),
                    IdAnexoRespuesta = record.id_anexo_respuesta,
                    DocumentContextId = record.id,
                    OperationId = options.OperationId,
                    StableSourceId = record.stable_source_id,
                    DocprocJobId = documentProcessing.DocprocJobId,
                    ProcessorType = documentProcessing.ProcessorType,
                    ProcessorJobId = documentProcessing.ProcessorJobId,
                    DocumentProcessingStatus = documentProcessing.OriginalStatus ?? documentProcessing.NormalizedStatus,
                    ExtractedText = documentProcessing.ExtractedText,
                    Artifacts = documentProcessing.Artifacts,
                    ErrorCode = documentProcessing.ErrorCode,
                    UserMessage = documentProcessing.UserMessage,
                    UsuarioId = options.UsuarioId,
                    RequestId = options.RequestId,
                    DefaultDbAlias = options.DefaultDbAlias,
                    FragmentMaxChars = options.FragmentMaxChars,
                    MaxFragments = options.MaxFragments,
                    Metadata = documentProcessing.Artifacts
                        .Where(x => !string.IsNullOrWhiteSpace(x.ArtifactType) && !string.IsNullOrWhiteSpace(x.ArtifactHash))
                        .GroupBy(x => x.ArtifactType, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(x => $"artifact_{x.Key}_hash", x => x.First().ArtifactHash!, StringComparer.OrdinalIgnoreCase)
                },
                CancellationToken.None);

            if (!result.Success)
            {
                return BuildItem(record.stable_source_id, record, RespuestaHistoricalDocumentExtractionStatuses.Failed, result.ErrorCode ?? "CTX_HIST_DOCPROC_PERSIST_FAILED", sw, extension);
            }

            return BuildItem(record.stable_source_id, record, result.ExtractionStatus, result.ErrorCode, sw, extension, result.FragmentCount);
        }

        private static bool ShouldClearFragments(
            string status,
            List<RespuestaHistoricalDocumentExtractionFragment> fragments,
            RespuestaHistoricalDocumentIndexRecord record)
        {
            if (record.id <= 0)
            {
                return false;
            }

            return !string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                || fragments.Count == 0;
        }

        private async Task<AppResponses<int>> ClearFragmentsAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options)
        {
            var existingFragments = await _documentIndexRepository.CountFragmentsByDocumentContextIdsAsync([record.id], options.DefaultDbAlias, options.RequestId);
            if (!existingFragments.success)
            {
                return existingFragments;
            }

            if (existingFragments.data <= 0)
            {
                return new AppResponses<int>
                {
                    success = true,
                    message = "No existen fragmentos previos",
                    data = 0,
                    meta = new AppMeta { Status = "success", RequestId = options.RequestId, Total = 0 },
                    errors = []
                };
            }

            return await _documentIndexRepository.DeleteFragmentsByDocumentContextIdAsync(record.id, options.DefaultDbAlias, options.RequestId);
        }

        private async Task<AppResponses<int>> PersistFragmentsAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options,
            List<RespuestaHistoricalDocumentExtractionFragment> fragments,
            string? extension,
            RespuestaHistoricalOcrResult? ocr)
        {
            if (options.Force)
            {
                var clearResult = await ClearFragmentsAsync(record, options);
                if (!clearResult.success)
                {
                    return clearResult;
                }
            }

            var inserted = 0;
            foreach (var fragment in fragments)
            {
                var insertResult = await _documentIndexRepository.InsertFragmentAsync(new RespuestaHistoricalDocumentFragmentRecord
                {
                    document_context_id = record.id,
                    stable_source_id = record.stable_source_id,
                    stable_source_hash = ComputeStableSourceHash(record.stable_source_id),
                    fragment_id = fragment.FragmentId,
                    fragment_hash = ComputeFragmentHash(record.stable_source_id, fragment),
                    sequence = fragment.Sequence,
                    fragment_text = fragment.Text,
                    token_estimate = Math.Max(1, fragment.Text.Length / 4),
                    metadata_json = JsonSerializer.Serialize(new
                    {
                        extension,
                        ocr = ocr == null
                            ? null
                            : new
                            {
                                attempted = true,
                                provider = ocr.Provider,
                                languages = ocr.Languages,
                                mean_confidence = ocr.MeanConfidence,
                                duration_ms = ocr.DurationMs
                            }
                    }, JsonOptions),
                    created_at = DateTime.UtcNow
                }, options.DefaultDbAlias, options.RequestId);

                if (!insertResult.success)
                {
                    return insertResult;
                }

                inserted += Math.Max(1, insertResult.data);
            }

            return new AppResponses<int>
            {
                success = true,
                message = "OK",
                data = inserted,
                meta = new AppMeta { Status = "success", RequestId = options.RequestId, Total = inserted },
                errors = []
            };
        }

        private Task InsertOcrEventAsync(
            RespuestaHistoricalDocumentExtractionOptions options,
            RespuestaHistoricalDocumentIndexRecord record,
            string eventStatus,
            string? errorCode,
            string? errorMessage,
            RespuestaHistoricalOcrResult? ocr)
        {
            return _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
            {
                operation_id = options.OperationId,
                event_type = "document_extraction_ocr",
                event_status = eventStatus,
                id_respuesta_radicado = record.id_respuesta_radicado,
                id_anexo_respuesta = record.id_anexo_respuesta,
                id_documento = record.id_documento,
                gabinete = record.gabinete,
                payload_json = JsonSerializer.Serialize(new
                {
                    record.stable_source_id,
                    provider = ocr?.Provider ?? options.OcrProvider,
                    mean_confidence = ocr?.MeanConfidence,
                    duration_ms = ocr?.DurationMs
                }, JsonOptions),
                error_code = errorCode,
                error_message = Sanitize(errorMessage),
                created_at = DateTime.UtcNow,
                processed_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private async Task<FileResolutionResult> ResolveDocumentFileAsync(
            RespuestaHistoricalDocumentIndexRecord record,
            StorageDocumentLocationModel location,
            RespuestaHistoricalDocumentExtractionOptions options)
        {
            var routes = await _routeRepository.GetRoutesAsync(record.gabinete, options.DefaultDbAlias);
            if (routes == null || routes.Count == 0)
            {
                return FileResolutionResult.Fail("CTX_HIST_DOC_ROUTE_NOT_FOUND", "No existe ruta activa de almacenamiento");
            }

            var seenRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var route in routes)
            {
                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    continue;
                }

                var root = Path.GetFullPath(route.RutaAlmacenamiento.Trim().Replace('/', Path.DirectorySeparatorChar));
                if (!seenRoots.Add(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)))
                {
                    continue;
                }

                try
                {
                    var folder = _folderPolicy.ResolveFolder(route.RutaAlmacenamiento, record.gabinete, location.Disco, location.Carpeta);
                    var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                    var finalFolder = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);
                    if (!Directory.Exists(finalFolder))
                    {
                        continue;
                    }

                    var file = ResolveDocumentFile(finalFolder, record.id_documento);
                    if (!string.IsNullOrWhiteSpace(file))
                    {
                        return FileResolutionResult.Ok(file);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "RespuestaHistoricalDocumentExtraction route resolution failed stableSourceId={StableSourceId} idDocumento={IdDocumento} gabinete={Gabinete} requestId={RequestId}",
                        record.stable_source_id,
                        record.id_documento,
                        record.gabinete,
                        options.RequestId);
                }
            }

            return FileResolutionResult.Fail("CTX_HIST_DOC_FILE_NOT_FOUND", "Documento fisico no encontrado");
        }

        private static string? ResolveDocumentFile(string folder, long idDocumento)
        {
            var baseName = $"DIG{idDocumento:D8}";
            return Directory.GetFiles(folder, $"{baseName}.*", SearchOption.TopDirectoryOnly)
                .Where(f => !string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        private async Task<TextExtractionResult> ExtractTextAsync(
            string filePath,
            string extension,
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options)
        {
            try
            {
                if (IsOfficeExtension(extension))
                {
                    var office = await _officeTextExtractor.ExtractAsync(new RespuestaHistoricalOfficeTextExtractionRequest
                    {
                        FilePath = filePath,
                        Extension = extension,
                        OperationId = options.OperationId,
                        RequestId = options.RequestId,
                        StableSourceId = record.stable_source_id,
                        DocumentContextId = record.id,
                        IdDocumento = record.id_documento,
                        MaxChars = options.MaxExtractedChars
                    });

                    return office.Success
                        ? TextExtractionResult.Ok(SanitizeExtractedText(office.Text, options.MaxExtractedChars), office.PageCount)
                        : TextExtractionResult.Fail(
                            office.ErrorCode ?? "CTX_HIST_DOC_READER_FAILED",
                            office.ErrorMessage ?? "No fue posible extraer texto Office",
                            office.TerminalStatus ?? RespuestaHistoricalDocumentExtractionStatuses.Failed);
                }

                return extension switch
                {
                    ".txt" => TextExtractionResult.Ok(SanitizeExtractedText(File.ReadAllText(filePath, Encoding.UTF8), options.MaxExtractedChars), 1),
                    ".pdf" => ExtractPdfText(filePath, options.MaxExtractedChars),
                    _ => TextExtractionResult.Fail(
                        "CTX_HIST_DOC_UNSUPPORTED_EXTENSION",
                        "Extension no soportada para extraccion textual",
                        RespuestaHistoricalDocumentExtractionStatuses.Unsupported)
                };
            }
            catch (Exception ex)
            {
                return TextExtractionResult.Fail(
                    "CTX_HIST_DOC_READER_FAILED",
                    Sanitize(ex.Message),
                    RespuestaHistoricalDocumentExtractionStatuses.Failed);
            }
        }

        private static TextExtractionResult ExtractPdfText(string filePath, int maxChars)
        {
            var builder = new StringBuilder();
            using var reader = new PdfReader(filePath);
            using var pdf = new PdfDocument(reader);
            for (var page = 1; page <= pdf.GetNumberOfPages() && builder.Length < maxChars; page++)
            {
                builder.AppendLine(PdfTextExtractor.GetTextFromPage(pdf.GetPage(page)));
            }

            return TextExtractionResult.Ok(SanitizeExtractedText(builder.ToString(), maxChars), pdf.GetNumberOfPages());
        }

        private static List<RespuestaHistoricalDocumentExtractionFragment> BuildFragments(
            string stableSourceId,
            string text,
            int fragmentMaxChars,
            int maxFragments)
        {
            var fragments = new List<RespuestaHistoricalDocumentExtractionFragment>();
            var normalized = SanitizeExtractedText(text, int.MaxValue);
            if (string.IsNullOrWhiteSpace(normalized))
            {
                return fragments;
            }

            var sequence = 1;
            for (var index = 0; index < normalized.Length && fragments.Count < maxFragments; index += fragmentMaxChars)
            {
                var length = Math.Min(fragmentMaxChars, normalized.Length - index);
                var fragmentText = normalized.Substring(index, length).Trim();
                if (fragmentText.Length == 0)
                {
                    continue;
                }

                fragments.Add(new RespuestaHistoricalDocumentExtractionFragment
                {
                    FragmentId = $"{stableSourceId}:fragment:{sequence:D4}",
                    Sequence = sequence,
                    Text = fragmentText
                });
                sequence++;
            }

            return fragments;
        }

        private Task InsertOperationAsync(RespuestaHistoricalDocumentExtractionOptions options)
        {
            return _operationRepository.InsertAsync(new RespuestaHistoricalIndexOperationRecord
            {
                operation_id = options.OperationId,
                operation_type = "document_extraction",
                operation_status = "running",
                request_id = options.RequestId,
                default_db_alias = options.DefaultDbAlias,
                reason = options.Reason,
                dry_run = options.DryRun,
                force = options.Force,
                batch_size = options.BatchSize,
                max_registros = options.Documents.Count,
                started_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private Task InsertEventAsync(
            RespuestaHistoricalDocumentExtractionOptions options,
            RespuestaHistoricalDocumentIndexRecord record,
            string status,
            string? errorCode,
            string? errorMessage)
        {
            return _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
            {
                operation_id = options.OperationId,
                event_type = "document_extraction",
                event_status = status,
                id_respuesta_radicado = record.id_respuesta_radicado,
                id_anexo_respuesta = record.id_anexo_respuesta,
                id_documento = record.id_documento,
                gabinete = record.gabinete,
                payload_json = JsonSerializer.Serialize(new { record.stable_source_id, status }, JsonOptions),
                error_code = errorCode,
                error_message = errorMessage,
                created_at = DateTime.UtcNow,
                processed_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private static void NormalizeOptions(RespuestaHistoricalDocumentExtractionOptions options)
        {
            options.OperationId = string.IsNullOrWhiteSpace(options.OperationId)
                ? $"doc-extract-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..45]
                : options.OperationId.Trim();
            options.RequestId = string.IsNullOrWhiteSpace(options.RequestId)
                ? Guid.NewGuid().ToString("N")
                : options.RequestId.Trim();
            options.DefaultDbAlias = options.DefaultDbAlias.Trim();
            options.BatchSize = Math.Clamp(options.BatchSize, 1, 1000);
            options.MaxFileBytes = Math.Clamp(options.MaxFileBytes, 1, 100 * 1024 * 1024);
            options.MaxExtractedChars = Math.Clamp(options.MaxExtractedChars, 1, 500_000);
            options.FragmentMaxChars = Math.Clamp(options.FragmentMaxChars, 250, 8_000);
            options.MaxFragments = Math.Clamp(options.MaxFragments, 1, 500);
            options.OcrProvider = string.IsNullOrWhiteSpace(options.OcrProvider) ? "TesseractLocal" : options.OcrProvider.Trim();
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionBatchResult> ValidateOptions(
            RespuestaHistoricalDocumentExtractionOptions? options)
        {
            if (options == null)
            {
                return Failure(new RespuestaHistoricalDocumentExtractionBatchResult(), "CTX_HIST_DOC_OPTIONS_REQUIRED", string.Empty, "Opciones requeridas");
            }

            if (string.IsNullOrWhiteSpace(options.DefaultDbAlias))
            {
                return Failure(new RespuestaHistoricalDocumentExtractionBatchResult(), "CTX_HIST_DOC_ALIAS_REQUIRED", options.RequestId, "DefaultDbAlias requerido");
            }

            if (options.Force && string.IsNullOrWhiteSpace(options.Reason))
            {
                return Failure(new RespuestaHistoricalDocumentExtractionBatchResult(), "CTX_HIST_DOC_REASON_REQUIRED", options.RequestId, "Reason requerido cuando force=true");
            }

            if (options.Documents == null || options.Documents.Count == 0)
            {
                return Failure(new RespuestaHistoricalDocumentExtractionBatchResult(), "CTX_HIST_DOC_DOCUMENTS_REQUIRED", options.RequestId, "Documents requerido");
            }

            if (options.BatchSize <= 0 || options.BatchSize > 1000)
            {
                return Failure(new RespuestaHistoricalDocumentExtractionBatchResult(), "CTX_HIST_DOC_BATCH_INVALID", options.RequestId, "BatchSize debe estar entre 1 y 1000");
            }

            return Success(new RespuestaHistoricalDocumentExtractionBatchResult(), "OK", options.RequestId);
        }

        private static void CountStatus(RespuestaHistoricalDocumentExtractionBatchResult result, string status)
        {
            if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase))
            {
                result.ReadyCount++;
            }
            else if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.PendingOcr, StringComparison.OrdinalIgnoreCase))
            {
                result.PendingOcrCount++;
            }
            else if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Unsupported, StringComparison.OrdinalIgnoreCase))
            {
                result.UnsupportedCount++;
            }
            else if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Skipped, StringComparison.OrdinalIgnoreCase))
            {
                result.SkippedCount++;
            }
            else
            {
                result.FailedCount++;
            }

            if (result.Items.LastOrDefault() is { OcrAttempted: true } last)
            {
                result.OcrProcessedCount++;
                if (string.Equals(last.ExtractionStatus, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase))
                {
                    result.OcrReadyCount++;
                }
                else if (string.Equals(last.ExtractionStatus, RespuestaHistoricalDocumentExtractionStatuses.PendingOcr, StringComparison.OrdinalIgnoreCase))
                {
                    result.OcrPendingCount++;
                }
                else if (string.Equals(last.ExtractionStatus, RespuestaHistoricalDocumentExtractionStatuses.Failed, StringComparison.OrdinalIgnoreCase))
                {
                    result.OcrFailedCount++;
                }
            }
        }

        private static RespuestaHistoricalDocumentExtractionItemResult BuildItem(
            string stableSourceId,
            RespuestaHistoricalDocumentIndexRecord? record,
            string status,
            string? errorCode,
            Stopwatch sw,
            string? extension = null,
            int fragmentCount = 0,
            int extractedChars = 0,
            RespuestaHistoricalOcrResult? ocr = null)
        {
            sw.Stop();
            return new RespuestaHistoricalDocumentExtractionItemResult
            {
                StableSourceId = stableSourceId,
                IdRespuestaRadicado = record?.id_respuesta_radicado,
                IdDocumento = record?.id_documento ?? 0,
                Gabinete = record?.gabinete ?? string.Empty,
                Extension = extension ?? record?.extension,
                ExtractionStatus = status,
                ErrorCode = errorCode,
                FragmentCount = fragmentCount,
                ExtractedChars = extractedChars,
                OcrAttempted = ocr != null,
                OcrProvider = ocr?.Provider,
                OcrMeanConfidence = ocr?.MeanConfidence,
                DurationMs = sw.ElapsedMilliseconds
            };
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionBatchResult> Success(
            RespuestaHistoricalDocumentExtractionBatchResult data,
            string message,
            string requestId)
        {
            return new AppResponses<RespuestaHistoricalDocumentExtractionBatchResult>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = data.MetaStatus, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionBatchResult> Failure(
            RespuestaHistoricalDocumentExtractionBatchResult data,
            string code,
            string requestId,
            string? detail)
        {
            var message = Sanitize(detail);
            data.MetaStatus = "failed";
            return new AppResponses<RespuestaHistoricalDocumentExtractionBatchResult>
            {
                success = false,
                message = $"{message}. Code={code}. RequestId={requestId}",
                data = data,
                meta = new AppMeta { Status = "failed", RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = "DocumentExtraction",
                        Code = code,
                        Field = "contextoHistoricoDocumentExtraction",
                        Message = message
                    }
                ]
            };
        }

        private static string ComputeHash(string filePath)
        {
            using var stream = File.OpenRead(filePath);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        private static string ComputeStableSourceHash(string stableSourceId)
        {
            var bytes = Encoding.UTF8.GetBytes(stableSourceId ?? string.Empty);
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        private static string ComputeFragmentHash(string stableSourceId, RespuestaHistoricalDocumentExtractionFragment fragment)
        {
            var source = $"{stableSourceId ?? string.Empty}|{fragment.Sequence}|{fragment.Text}";
            var bytes = Encoding.UTF8.GetBytes(source);
            return Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        }

        private static TextQualityResult EvaluateTextQuality(string? text)
        {
            var normalized = SanitizeExtractedText(text, int.MaxValue);
            if (normalized.Length < 40)
            {
                return TextQualityResult.NotUsable("Texto extraido insuficiente; requiere OCR");
            }

            var suspicious = 0;
            var latin1Noise = 0;
            var readable = 0;
            var content = 0;
            foreach (var ch in normalized)
            {
                if (!char.IsWhiteSpace(ch))
                {
                    content++;
                }

                if (char.IsLetterOrDigit(ch)
                    || char.IsWhiteSpace(ch)
                    || ch is '.' or ',' or ':' or ';' or '-' or '_' or '/' or '(' or ')' or '#')
                {
                    readable++;
                }

                if (IsCorruptExtractionChar(ch))
                {
                    suspicious++;
                }

                if (IsLatin1NoiseChar(ch))
                {
                    latin1Noise++;
                }
            }

            if (content == 0)
            {
                return TextQualityResult.NotUsable("Texto extraido vacio; requiere OCR");
            }

            var suspiciousRatio = (double)suspicious / content;
            var readableRatio = (double)readable / normalized.Length;
            if ((suspicious >= 12 && suspiciousRatio >= 0.02)
                || (latin1Noise >= 20 && readableRatio < 0.85)
                || (normalized.Length >= 120 && latin1Noise >= 12 && suspiciousRatio >= 0.015))
            {
                return TextQualityResult.NotUsable("Texto extraido con baja calidad o posible codificacion corrupta; requiere OCR");
            }

            return TextQualityResult.Usable();
        }

        private static bool IsCorruptExtractionChar(char ch)
        {
            return ch == '\uFFFD'
                || ch == '�'
                || ch == 'ï'
                || char.IsControl(ch)
                || IsPrivateUseGlyph(ch)
                || IsLatin1NoiseChar(ch);
        }

        private static bool IsLatin1NoiseChar(char ch)
        {
            return ch is >= '\u00A1' and <= '\u00BF'
                or '\u00D7'
                or '\u00F7'
                or '\u00DE'
                or '\u00FE';
        }

        private static bool IsPrivateUseGlyph(char ch)
        {
            return ch is >= '\uE000' and <= '\uF8FF';
        }

        private static bool IsImageExtension(string extension)
        {
            return extension is ".tif" or ".tiff" or ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif";
        }

        private static bool IsUnsupportedExtension(string extension)
        {
            return extension is ".xls" or ".ppt" or ".pptx" or ".xml";
        }

        private static bool IsOfficeExtension(string extension)
        {
            return extension is ".doc" or ".docx" or ".xlsx";
        }

        private static string BuildSummary(List<RespuestaHistoricalDocumentExtractionFragment> fragments)
        {
            var text = string.Join(" ", fragments.Select(x => x.Text));
            return text.Length > 1000 ? text[..1000] : text;
        }

        private static string SanitizeExtractedText(string? value, int maxChars)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            var normalized = WhitespaceRegex.Replace(value.Replace('\0', ' '), " ").Trim();
            return normalized.Length > maxChars ? normalized[..maxChars] : normalized;
        }

        private static string Sanitize(string? detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return string.Empty;
            }

            if (detail.Contains("password", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("token", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("connection string", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("SELECT ", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("INSERT ", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase)
                || detail.Contains("DELETE ", StringComparison.OrdinalIgnoreCase))
            {
                return "Detalle tecnico sanitizado";
            }

            return detail.Length > 500 ? detail[..500] : detail;
        }

        private sealed record FileResolutionResult(bool Success, string? FilePath, string? ErrorCode, string? ErrorMessage)
        {
            public static FileResolutionResult Ok(string filePath) => new(true, filePath, null, null);
            public static FileResolutionResult Fail(string errorCode, string errorMessage) => new(false, null, errorCode, errorMessage);
        }

        private sealed record TextExtractionResult(bool Success, string Text, int? PageCount, string? ErrorCode, string? ErrorMessage, string? TerminalStatus)
        {
            public static TextExtractionResult Ok(string text, int? pageCount) => new(true, text, pageCount, null, null, null);
            public static TextExtractionResult Fail(string errorCode, string errorMessage, string terminalStatus) => new(false, string.Empty, null, errorCode, errorMessage, terminalStatus);
        }

        private sealed record TextQualityResult(bool IsUsable, string? Message)
        {
            public static TextQualityResult Usable() => new(true, null);
            public static TextQualityResult NotUsable(string message) => new(false, message);
        }
    }
}
