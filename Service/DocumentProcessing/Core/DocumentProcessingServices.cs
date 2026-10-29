using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Ocr;
using MiApp.Models.Models.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ReemplazoPdf;
using MiApp.Services.Service.DocumentProcessing.Ocr.Configuration;
using MiApp.Services.Service.DocumentProcessing.Ocr.Workers;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

namespace MiApp.Services.Service.DocumentProcessing.Core
{
    public interface IDocumentProcessingService
    {
        Task<DocumentProcessingJobAccepted> CreateStorageJobAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file,
            CancellationToken cancellationToken = default) => throw new NotSupportedException("STORAGE_PROCESSING_ASYNC_FACTORY_REQUIRED");

        Task<DocumentProcessingJobAccepted> CreateJobAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default);

        Task<DocumentProcessingJobStatus?> GetJobAsync(
            long jobId,
            string defaultDbAlias,
            CancellationToken cancellationToken = default);
    }

    public interface IDocumentProcessingSourceResolver
    {
        bool CanResolve(string sourceType);
        Task<DocumentProcessingSourceResolution> ResolveAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IDocumentProcessingStoredDocumentResolver
    {
        Task<DocumentProcessingSourceResolution> ResolveAsync(
            StoredDocumentReference reference,
            string defaultDbAlias,
            int? usuarioId,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrDocumentProcessorAdapter
    {
        Task<OcrProcessorAdapterResult> ProcessAsync(
            OcrProcessorAdapterRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrArtifactReflectionService
    {
        Task<IReadOnlyList<OcrArtifactReflectionResult>> ReflectAsync(
            long docprocJobId,
            long ocrJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public interface IDocumentProcessingOcrWorkerCoordinator
    {
        Task<DocumentProcessingOcrWorkerCoordinatorResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public sealed class DocumentProcessingService : IDocumentProcessingService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private readonly IDocumentProcessingRepository _repository;
        private readonly IEnumerable<IDocumentProcessingSourceResolver> _sourceResolvers;
        private readonly IOcrDocumentProcessorAdapter _ocrAdapter;
        private readonly IOfficeDocumentProcessorAdapter _officeAdapter;
        private readonly IOcrJobWorker _ocrWorker;
        private readonly IOcrArtifactReflectionService _ocrArtifactReflectionService;
        private readonly RespuestaHistoricalOcrOptions _ocrOptions;
        private readonly ILogger<DocumentProcessingService> _logger;
        private readonly IStorageProcessingJobFactory? _storageJobs;

        public DocumentProcessingService(
            IDocumentProcessingRepository repository,
            IEnumerable<IDocumentProcessingSourceResolver> sourceResolvers,
            IOcrDocumentProcessorAdapter ocrAdapter,
            IOfficeDocumentProcessorAdapter officeAdapter,
            IOcrJobWorker ocrWorker,
            IOcrArtifactReflectionService ocrArtifactReflectionService,
            IOptions<RespuestaHistoricalOcrOptions> ocrOptions,
            ILogger<DocumentProcessingService> logger,
            IStorageProcessingJobFactory? storageJobs = null)
        {
            _repository = repository;
            _sourceResolvers = sourceResolvers;
            _ocrAdapter = ocrAdapter;
            _officeAdapter = officeAdapter;
            _ocrWorker = ocrWorker;
            _ocrArtifactReflectionService = ocrArtifactReflectionService;
            _ocrOptions = ocrOptions?.Value ?? new RespuestaHistoricalOcrOptions();
            _logger = logger;
            _storageJobs = storageJobs;
        }

        public Task<DocumentProcessingJobAccepted> CreateStorageJobAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file,
            CancellationToken cancellationToken = default) => (_storageJobs
                ?? throw new StorageProcessingException("STORAGE_PROCESSING_ASYNC_FACTORY_REQUIRED")).CreateAsync(claim, file, cancellationToken);

        public async Task<DocumentProcessingJobAccepted> CreateJobAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default)
        {
            var operationId = string.IsNullOrWhiteSpace(request.OperationId())
                ? $"docproc-{Guid.NewGuid():N}"
                : request.OperationId();

            var resolver = _sourceResolvers.FirstOrDefault(x => x.CanResolve(request.Source));
            if (resolver == null)
            {
                throw new InvalidOperationException($"Fuente Document Processing no soportada: {request.Source}");
            }

            var source = await resolver.ResolveAsync(request, cancellationToken);
            if (!source.Success)
            {
                var failedJobId = await CreateBaseJobAsync(
                    request,
                    operationId,
                    source,
                    DocumentProcessingProcessors.Unsupported,
                    DocumentProcessingStatuses.Unsupported,
                    cancellationToken);

                await _repository.FailJobAsync(
                    failedJobId,
                    DocumentProcessingStatuses.Unsupported,
                    source.ErrorCode ?? "DOCPROC_SOURCE_UNSUPPORTED",
                    source.ErrorMessage ?? "Fuente no resuelta para procesamiento documental.",
                    request.DefaultDbAlias,
                    request.Usuario);

                return Accepted(failedJobId, DocumentProcessingStatuses.Unsupported, DocumentProcessingProcessors.Unsupported);
            }

            var processorType = SelectProcessor(source.FileExtension);
            var initialStatus = processorType is DocumentProcessingProcessors.Ocr or DocumentProcessingProcessors.Office
                ? DocumentProcessingStatuses.Queued
                : DocumentProcessingStatuses.Unsupported;

            var jobId = await CreateBaseJobAsync(request, operationId, source, processorType, initialStatus, cancellationToken);
            await _repository.CreateEventAsync(new DocumentProcessingEvent
            {
                DocprocJobId = jobId,
                EventType = "docproc_processor_selected",
                EventStatus = initialStatus,
                Message = processorType,
                MetadataJson = SafeMetadata(request.Metadata),
                CreatedAt = DateTime.UtcNow
            }, request.DefaultDbAlias, request.Usuario);

            if (processorType == DocumentProcessingProcessors.Office)
            {
                var office = await _officeAdapter.ProcessAsync(new OfficeProcessorAdapterRequest
                {
                    DocprocJobId = jobId,
                    OperationId = operationId,
                    StableSourceId = source.StableSourceId,
                    InputFilePath = source.InputFilePath,
                    FileExtension = source.FileExtension,
                    InputFileHash = source.InputFileHash,
                    FileSizeBytes = source.FileSizeBytes,
                    RequestedProfileKey = request.RequestedProfileKey,
                    RequestedOutput = request.RequestedOutput ?? Array.Empty<string>(),
                    Metadata = request.Metadata,
                    DefaultDbAlias = request.DefaultDbAlias,
                    Usuario = request.Usuario,
                    UsuarioId = request.UsuarioId
                }, cancellationToken);

                await _repository.AttachProcessorAsync(
                    jobId,
                    DocumentProcessingProcessors.Office,
                    office.OfficeJobId,
                    office.Status,
                    request.DefaultDbAlias,
                    request.Usuario);

                await _repository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = jobId,
                    EventType = "docproc_office_job_created",
                    EventStatus = office.Status,
                    Message = office.OfficeJobId?.ToString(),
                    ErrorCode = office.ErrorCode,
                    CreatedAt = DateTime.UtcNow
                }, request.DefaultDbAlias, request.Usuario);

                if (office.Status != DocumentProcessingStatuses.Queued)
                {
                    await _repository.FailJobAsync(
                        jobId,
                        office.Status,
                        office.ErrorCode ?? "DOCPROC_OFFICE_QUEUE_FAILED",
                        office.ErrorMessage ?? "No fue posible encolar el job Office.",
                        request.DefaultDbAlias,
                        request.Usuario);
                }

                _logger.LogInformation(
                    "docproc_office_job_created operationId={OperationId} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} officeJobId={OfficeJobId} sourceType={SourceType}",
                    operationId,
                    source.StableSourceId,
                    jobId,
                    office.OfficeJobId,
                    source.SourceType);

                return Accepted(jobId, office.Status, DocumentProcessingProcessors.Office);
            }

            if (processorType != DocumentProcessingProcessors.Ocr)
            {
                await _repository.FailJobAsync(
                    jobId,
                    DocumentProcessingStatuses.Unsupported,
                    "DOCPROC_PROCESSOR_UNSUPPORTED",
                    "El tipo de archivo no requiere OCR o no esta soportado por este procesador.",
                    request.DefaultDbAlias,
                    request.Usuario);

                return Accepted(jobId, DocumentProcessingStatuses.Unsupported, processorType);
            }

            var ocr = await _ocrAdapter.ProcessAsync(new OcrProcessorAdapterRequest
            {
                DocprocJobId = jobId,
                OperationId = operationId,
                StableSourceId = source.StableSourceId,
                SourceType = source.SourceType,
                InputFilePath = source.InputFilePath,
                FileExtension = source.FileExtension,
                DetectedMimeType = source.DetectedMimeType,
                FileSizeBytes = source.FileSizeBytes,
                RequestedProfileKey = request.RequestedProfileKey,
                Metadata = request.Metadata,
                DefaultDbAlias = request.DefaultDbAlias,
                Usuario = request.Usuario
            }, cancellationToken);

            await _repository.AttachProcessorAsync(
                jobId,
                DocumentProcessingProcessors.Ocr,
                ocr.OcrJobId,
                ocr.Status,
                request.DefaultDbAlias,
                request.Usuario);

            await _repository.CreateEventAsync(new DocumentProcessingEvent
            {
                DocprocJobId = jobId,
                EventType = "docproc_ocr_job_created",
                EventStatus = ocr.Status,
                Message = ocr.OcrJobId?.ToString(),
                ErrorCode = ocr.ErrorCode,
                CreatedAt = DateTime.UtcNow
            }, request.DefaultDbAlias, request.Usuario);

            _logger.LogInformation(
                "docproc_ocr_job_created operationId={OperationId} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} ocrJobId={OcrJobId} sourceType={SourceType}",
                operationId,
                source.StableSourceId,
                jobId,
                ocr.OcrJobId,
                source.SourceType);

            var syncDecision = ResolveSyncExecution(request, source);
            if (syncDecision.Requested && !syncDecision.Allowed)
            {
                await _repository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = jobId,
                    EventType = "docproc_ocr_sync_bypassed",
                    EventStatus = DocumentProcessingStatuses.Queued,
                    Message = syncDecision.Reason,
                    CreatedAt = DateTime.UtcNow
                }, request.DefaultDbAlias, request.Usuario);

                _logger.LogInformation(
                    "docproc_ocr_sync_bypassed operationId={OperationId} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} ocrJobId={OcrJobId} fileSizeBytes={FileSizeBytes} maxSyncFileBytes={MaxSyncFileBytes} reason={Reason}",
                    operationId,
                    source.StableSourceId,
                    jobId,
                    ocr.OcrJobId,
                    source.FileSizeBytes,
                    _ocrOptions.SyncExecution.MaxSyncFileBytes,
                    syncDecision.Reason);
            }

            if (syncDecision.Allowed && ocr.OcrJobId.HasValue)
            {
                var worker = await _ocrWorker.ExecuteJobAsync(ocr.OcrJobId.Value, request.DefaultDbAlias, request.Usuario, cancellationToken);
                var finalStatus = OcrProcessorStatusMapper.ToDocumentProcessingStatus(worker.FinalStatus);

                if (finalStatus is DocumentProcessingStatuses.Ready or DocumentProcessingStatuses.LowQuality)
                {
                    await _ocrArtifactReflectionService.ReflectAsync(
                        jobId,
                        ocr.OcrJobId.Value,
                        request.DefaultDbAlias,
                        request.Usuario,
                        cancellationToken);

                    await _repository.CompleteJobAsync(new DocumentProcessingJob
                    {
                        Id = jobId,
                        ProcessorType = DocumentProcessingProcessors.Ocr,
                        ProcessorJobId = ocr.OcrJobId,
                        Status = finalStatus,
                        FinishedAt = DateTime.UtcNow
                    }, request.DefaultDbAlias, request.Usuario);

                    await _repository.CreateEventAsync(new DocumentProcessingEvent
                    {
                        DocprocJobId = jobId,
                        EventType = "docproc_ocr_completed",
                        EventStatus = finalStatus,
                        Message = ocr.OcrJobId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        CreatedAt = DateTime.UtcNow
                    }, request.DefaultDbAlias, request.Usuario);

                    return Accepted(jobId, finalStatus, DocumentProcessingProcessors.Ocr);
                }

                await _repository.FailJobAsync(
                    jobId,
                    finalStatus,
                    worker.ErrorCode ?? "DOCPROC_OCR_FAILED",
                    worker.ErrorMessage ?? "OCR no pudo procesar el documento.",
                    request.DefaultDbAlias,
                    request.Usuario);

                await _repository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = jobId,
                    EventType = "docproc_ocr_failed",
                    EventStatus = finalStatus,
                    ErrorCode = worker.ErrorCode,
                    CreatedAt = DateTime.UtcNow
                }, request.DefaultDbAlias, request.Usuario);

                return Accepted(jobId, finalStatus, DocumentProcessingProcessors.Ocr);
            }

            return Accepted(jobId, ocr.Status, DocumentProcessingProcessors.Ocr);
        }

        public async Task<DocumentProcessingJobStatus?> GetJobAsync(
            long jobId,
            string defaultDbAlias,
            CancellationToken cancellationToken = default)
        {
            var job = await _repository.GetJobAsync(jobId, defaultDbAlias);
            if (job == null)
            {
                return null;
            }

            var artifacts = await _repository.ListArtifactsAsync(jobId, defaultDbAlias);
            return new DocumentProcessingJobStatus
            {
                JobId = job.Id,
                Status = job.Status,
                ProcessorType = job.ProcessorType,
                ProcessorJobId = job.ProcessorJobId,
                StableSourceId = job.StableSourceId,
                DeliveryTypes = artifacts.Select(x => x.ArtifactType).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                Artifacts = artifacts.Select(x => new DocumentProcessingArtifactView
                {
                    ArtifactId = x.Id,
                    Type = x.ArtifactType,
                    AccessPolicy = x.AccessPolicy,
                    ArtifactPath = x.ArtifactPath,
                    ArtifactHash = x.ArtifactHash,
                    SizeBytes = x.SizeBytes,
                    MimeType = x.MimeType
                }).ToList(),
                Errors = string.IsNullOrWhiteSpace(job.ErrorCode)
                    ? Array.Empty<DocumentProcessingError>()
                    : new[]
                    {
                        new DocumentProcessingError
                        {
                            Code = job.ErrorCode,
                            UserMessage = "El procesamiento documental no finalizo correctamente."
                        }
                    }
            };
        }

        private async Task<long> CreateBaseJobAsync(
            DocumentProcessingCreateRequest request,
            string operationId,
            DocumentProcessingSourceResolution source,
            string processorType,
            string status,
            CancellationToken cancellationToken)
        {
            return await _repository.CreateJobAsync(new DocumentProcessingJob
            {
                OperationId = operationId,
                SourceType = source.SourceType,
                RutaTemporalId = request.RutaTemporalId,
                ArchivoTemporalId = request.ArchivoTemporalId,
                StoredGabinete = request.StoredDocument?.Gabinete,
                StoredIdDocumento = request.StoredDocument?.IdDocumento,
                StoredAlias = request.StoredDocument?.Alias,
                StableSourceId = source.StableSourceId,
                InputFilePath = source.InputFilePath,
                InputFileHash = source.InputFileHash,
                InputFileSizeBytes = source.FileSizeBytes,
                FileExtension = source.FileExtension,
                DetectedMimeType = source.DetectedMimeType,
                ProcessorType = processorType,
                Status = status,
                Priority = request.Priority,
                RequestedOutputJson = JsonSerializer.Serialize(request.RequestedOutput ?? Array.Empty<string>(), JsonOptions),
                MetadataJson = SafeMetadata(request.Metadata),
                CreatedByUsuarioId = request.UsuarioId,
                CreatedAt = DateTime.UtcNow
            }, request.DefaultDbAlias, request.Usuario);
        }

        internal static string SelectProcessor(string extension)
        {
            var normalized = NormalizeExtension(extension);
            return normalized switch
            {
                "pdf" or "tif" or "tiff" or "jpg" or "jpeg" or "png" or "bmp" => DocumentProcessingProcessors.Ocr,
                "doc" or "docx" or "docm" or "dotx" or "dotm"
                    or "xls" or "xlsx" or "xlsm"
                    or "ppt"
                    or "rtf" or "txt" or "csv" or "tsv" => DocumentProcessingProcessors.Office,
                _ => DocumentProcessingProcessors.Unsupported
            };
        }

        private static string NormalizeExtension(string extension)
        {
            var normalized = extension.Trim().ToLowerInvariant();
            return normalized.StartsWith(".", StringComparison.Ordinal) ? normalized[1..] : normalized;
        }

        private static DocumentProcessingJobAccepted Accepted(long jobId, string status, string processorType)
        {
            return new DocumentProcessingJobAccepted
            {
                JobId = jobId,
                Status = status,
                ProcessorType = processorType,
                Accepted = status is DocumentProcessingStatuses.Queued or DocumentProcessingStatuses.Processing,
                StatusUrl = $"/api/document-processing/jobs/{jobId}"
            };
        }

        private static string? SafeMetadata(Dictionary<string, string>? metadata)
        {
            return metadata == null || metadata.Count == 0
                ? null
                : JsonSerializer.Serialize(metadata, JsonOptions);
        }

        private SyncExecutionDecision ResolveSyncExecution(
            DocumentProcessingCreateRequest request,
            DocumentProcessingSourceResolution source)
        {
            var requested = request.Metadata != null
                && request.Metadata.TryGetValue("executionMode", out var executionMode)
                && string.Equals(executionMode, "sync", StringComparison.OrdinalIgnoreCase);

            if (!requested)
            {
                return new SyncExecutionDecision(false, false, null);
            }

            if (!_ocrOptions.SyncExecution.AllowSynchronousExecution)
            {
                return new SyncExecutionDecision(true, false, "sync_disabled");
            }

            var maxSyncFileBytes = _ocrOptions.SyncExecution.MaxSyncFileBytes;
            if (maxSyncFileBytes > 0
                && source.FileSizeBytes.HasValue
                && source.FileSizeBytes.Value > maxSyncFileBytes)
            {
                return new SyncExecutionDecision(true, false, "file_too_large_for_sync");
            }

            return new SyncExecutionDecision(true, true, null);
        }

        private readonly record struct SyncExecutionDecision(bool Requested, bool Allowed, string? Reason);
    }

    public sealed class TemporaryUploadDocumentProcessingSourceResolver : IDocumentProcessingSourceResolver
    {
        private readonly IStorageLargeUploadService _uploadService;
        private readonly IStorageUploadPathResolver _pathResolver;

        public TemporaryUploadDocumentProcessingSourceResolver(
            IStorageLargeUploadService uploadService,
            IStorageUploadPathResolver pathResolver)
        {
            _uploadService = uploadService;
            _pathResolver = pathResolver;
        }

        public bool CanResolve(string sourceType)
        {
            return string.Equals(sourceType, DocumentProcessingSources.TemporaryUpload, StringComparison.OrdinalIgnoreCase);
        }

        public async Task<DocumentProcessingSourceResolution> ResolveAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.RutaTemporalId) || string.IsNullOrWhiteSpace(request.ArchivoTemporalId))
            {
            return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.TemporaryUpload, "DOCPROC_UPLOAD_REFERENCE_REQUIRED", "Referencia temporal incompleta.");
            }

            if (!request.UsuarioId.HasValue)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.TemporaryUpload, "DOCPROC_USER_REQUIRED", "Usuario requerido para validar ownership del upload.");
            }

            await _uploadService.EnsureCompletedAsync(
                request.RutaTemporalId,
                new[] { request.ArchivoTemporalId },
                request.UsuarioId.Value);

            var path = _pathResolver.GetFinalFilePath(request.RutaTemporalId, request.ArchivoTemporalId);
            return DocumentProcessingSourceResolutionFactory.FromPath(
                DocumentProcessingSources.TemporaryUpload,
                request.StableSourceId ?? $"temporary-upload:{request.RutaTemporalId}:{request.ArchivoTemporalId}",
                path);
        }
    }

    public sealed class PhysicalPathDocumentProcessingSourceResolver : IDocumentProcessingSourceResolver
    {
        private static readonly string DefaultSafeRoot = Path.GetFullPath(Path.GetTempPath());

        public bool CanResolve(string sourceType)
        {
            return string.Equals(sourceType, DocumentProcessingSources.PhysicalPath, StringComparison.OrdinalIgnoreCase);
        }

        public Task<DocumentProcessingSourceResolution> ResolveAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.FilePath))
            {
                return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.PhysicalPath, "DOCPROC_PHYSICAL_PATH_REQUIRED", "Ruta fisica requerida."));
            }

            if (!Path.IsPathRooted(request.FilePath))
            {
                return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.PhysicalPath, "DOCPROC_PHYSICAL_PATH_NOT_ROOTED", "Ruta fisica absoluta requerida."));
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(request.FilePath);
            }
            catch (Exception)
            {
                return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.PhysicalPath, "DOCPROC_PHYSICAL_PATH_INVALID", "Ruta fisica invalida."));
            }

            var allowedRoot = ResolveAllowedRoot(request.Metadata);
            if (!IsUnderRoot(fullPath, allowedRoot))
            {
                return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.PhysicalPath, "DOCPROC_PHYSICAL_PATH_OUTSIDE_ROOT", "Ruta fisica fuera de raiz segura."));
            }

            if (!File.Exists(fullPath))
            {
                return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.PhysicalPath, "DOCPROC_PHYSICAL_PATH_NOT_FOUND", "Archivo fisico no existe."));
            }

            return Task.FromResult(DocumentProcessingSourceResolutionFactory.FromPath(
                DocumentProcessingSources.PhysicalPath,
                request.StableSourceId ?? $"physical-path:{Path.GetFileName(fullPath)}",
                fullPath));
        }

        private static string ResolveAllowedRoot(IReadOnlyDictionary<string, string>? metadata)
        {
            if (metadata != null
                && (metadata.TryGetValue("allowedPhysicalPathRoot", out var allowedRoot)
                    || metadata.TryGetValue("physicalPathRoot", out allowedRoot))
                && !string.IsNullOrWhiteSpace(allowedRoot))
            {
                return Path.GetFullPath(allowedRoot.Trim());
            }

            return DefaultSafeRoot;
        }

        private static bool IsUnderRoot(string fullPath, string rootPath)
        {
            var normalizedRoot = Path.GetFullPath(rootPath)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var normalizedPath = Path.GetFullPath(fullPath);
            return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }
    }

    public sealed class StoredDocumentProcessingSourceResolver : IDocumentProcessingSourceResolver
    {
        private readonly IDocumentProcessingStoredDocumentResolver _storedResolver;

        public StoredDocumentProcessingSourceResolver(IDocumentProcessingStoredDocumentResolver storedResolver)
        {
            _storedResolver = storedResolver;
        }

        public bool CanResolve(string sourceType)
        {
            return string.Equals(sourceType, DocumentProcessingSources.StoredDocument, StringComparison.OrdinalIgnoreCase);
        }

        public async Task<DocumentProcessingSourceResolution> ResolveAsync(
            DocumentProcessingCreateRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request.StoredDocument == null)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_STORED_DOCUMENT_REQUIRED", "Referencia de documento almacenado requerida.");
            }

            return await _storedResolver.ResolveAsync(
                request.StoredDocument,
                request.DefaultDbAlias,
                request.UsuarioId,
                cancellationToken);
        }
    }

    public sealed class NotConfiguredStoredDocumentResolver : IDocumentProcessingStoredDocumentResolver
    {
        public Task<DocumentProcessingSourceResolution> ResolveAsync(
            StoredDocumentReference reference,
            string defaultDbAlias,
            int? usuarioId,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(DocumentProcessingSourceResolutionFactory.Fail(
                DocumentProcessingSources.StoredDocument,
                "DOCPROC_STORED_RESOLVER_NOT_CONFIGURED",
                "Resolver de documento almacenado no registrado para este entorno."));
        }
    }

    public sealed class StoredDocumentDocumentProcessingResolver : IDocumentProcessingStoredDocumentResolver
    {
        private readonly IReemplazoPdfDocumentLocationRepository _locationRepository;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IStoragePathResolver _pathResolver;

        public StoredDocumentDocumentProcessingResolver(
            IReemplazoPdfDocumentLocationRepository locationRepository,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IStoragePathResolver pathResolver)
        {
            _locationRepository = locationRepository;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _pathResolver = pathResolver;
        }

        public async Task<DocumentProcessingSourceResolution> ResolveAsync(
            StoredDocumentReference reference,
            string defaultDbAlias,
            int? usuarioId,
            CancellationToken cancellationToken = default)
        {
            if (usuarioId.GetValueOrDefault() <= 0)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_USER_REQUIRED", "Usuario requerido para resolver documento almacenado.");
            }

            if (string.IsNullOrWhiteSpace(reference.Gabinete) || reference.IdDocumento <= 0)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_STORED_REFERENCE_INVALID", "Referencia de documento almacenado invalida.");
            }

            var gabinete = reference.Gabinete.Trim();
            var alias = string.IsNullOrWhiteSpace(reference.Alias) ? defaultDbAlias : reference.Alias.Trim();
            var location = await _locationRepository.GetLocationByIdAsync(gabinete, reference.IdDocumento, alias);
            if (location == null)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_STORED_DOCUMENT_NOT_FOUND", "Documento almacenado no encontrado.");
            }

            if (location.Disco <= 0 || location.Carpeta <= 0 || location.Paginas < 0)
            {
                return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_STORED_LOCATION_INVALID", "Metadata fisica del documento almacenado invalida.");
            }

            var routes = await _routeRepository.GetRoutesAsync(gabinete, alias);
            foreach (var route in routes.Where(x => x != null && !string.IsNullOrWhiteSpace(x.RutaAlmacenamiento)))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var folder = _folderPolicy.ResolveFolder(route.RutaAlmacenamiento, gabinete, location.Disco, location.Carpeta);
                var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                var finalFolder = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);
                if (!Directory.Exists(finalFolder))
                {
                    continue;
                }

                var file = ResolvePrimaryStoredFile(finalFolder, reference.IdDocumento, location.Paginas);
                if (string.IsNullOrWhiteSpace(file))
                {
                    continue;
                }

                return DocumentProcessingSourceResolutionFactory.FromPath(
                    DocumentProcessingSources.StoredDocument,
                    reference.StableSourceId ?? $"stored-document:{gabinete}:{reference.IdDocumento}",
                    file);
            }

            return DocumentProcessingSourceResolutionFactory.Fail(DocumentProcessingSources.StoredDocument, "DOCPROC_STORED_FILE_NOT_FOUND", "Archivo fisico del documento almacenado no encontrado.");
        }

        private static string? ResolvePrimaryStoredFile(string folder, long idDocumento, int paginas)
        {
            var baseName = $"DIG{idDocumento:D8}";
            var candidates = Directory.GetFiles(folder, $"{baseName}.*", SearchOption.TopDirectoryOnly)
                .Where(f => !string.Equals(Path.GetExtension(f), ".xml", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (candidates.Count == 0)
            {
                return null;
            }

            var primaryTif = candidates.FirstOrDefault(f =>
                string.Equals(Path.GetExtension(f), ".tif", StringComparison.OrdinalIgnoreCase)
                || string.Equals(Path.GetExtension(f), ".tiff", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(primaryTif))
            {
                return primaryTif;
            }

            return candidates
                .OrderByDescending(f => string.Equals(Path.GetExtension(f), ".pdf", StringComparison.OrdinalIgnoreCase))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .First();
        }
    }

    public sealed class OcrDocumentProcessorAdapter : IOcrDocumentProcessorAdapter
    {
        private readonly IOcrConfigurationResolver _configurationResolver;
        private readonly IOcrJobQueueService _queueService;

        public OcrDocumentProcessorAdapter(
            IOcrConfigurationResolver configurationResolver,
            IOcrJobQueueService queueService)
        {
            _configurationResolver = configurationResolver;
            _queueService = queueService;
        }

        public async Task<OcrProcessorAdapterResult> ProcessAsync(
            OcrProcessorAdapterRequest request,
            CancellationToken cancellationToken = default)
        {
            var configuration = await _configurationResolver.ResolveAsync(new ResolveOcrConfigurationRequestDto
            {
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                FileExtension = request.FileExtension,
                SourceKind = ResolveOcrSourceKind(request.FileExtension),
                RequestedProfileKey = request.RequestedProfileKey,
                FileSizeBytes = request.FileSizeBytes,
                DefaultDbAlias = request.DefaultDbAlias,
                Metadata = request.Metadata == null ? null : new Dictionary<string, string>(request.Metadata)
            }, cancellationToken);

            if (!configuration.Success)
            {
                return new OcrProcessorAdapterResult
                {
                    DocprocJobId = request.DocprocJobId,
                    Status = DocumentProcessingStatuses.Failed,
                    ErrorCode = configuration.ErrorCode ?? "DOCPROC_OCR_CONFIG_FAILED",
                    ErrorMessage = configuration.UserMessage
                };
            }

            var queued = await _queueService.CreateQueuedJobAsync(new CreateOcrQueueJobRequest
            {
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                InputFilePath = request.InputFilePath,
                InputFileSizeBytes = request.FileSizeBytes,
                Provider = configuration.Provider,
                ProfileConfigId = configuration.ProfileConfigId,
                SelectedConfigJson = JsonSerializer.Serialize(configuration.Snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web)),
                DefaultDbAlias = request.DefaultDbAlias,
                Usuario = request.Usuario,
                Metadata = request.Metadata == null ? null : new Dictionary<string, string>(request.Metadata)
            }, cancellationToken);

            if (queued == null)
            {
                return new OcrProcessorAdapterResult
                {
                    DocprocJobId = request.DocprocJobId,
                    Status = DocumentProcessingStatuses.Failed,
                    ErrorCode = "DOCPROC_OCR_QUEUE_FAILED",
                    ErrorMessage = "No fue posible encolar el job OCR."
                };
            }

            return new OcrProcessorAdapterResult
            {
                DocprocJobId = request.DocprocJobId,
                OcrJobId = queued.OcrJobId,
                Status = DocumentProcessingStatuses.Queued
            };
        }

        internal static string ResolveOcrSourceKind(string fileExtension)
        {
            var normalized = fileExtension.Trim().TrimStart('.').ToLowerInvariant();
            return normalized switch
            {
                "pdf" => "pdf",
                "jpg" or "jpeg" or "png" or "tif" or "tiff" or "bmp" => "image",
                _ => "generic"
            };
        }
    }

    public sealed class OcrArtifactReflectionService : IOcrArtifactReflectionService
    {
        private readonly IOcrArtifactRepository _ocrArtifactRepository;
        private readonly IDocumentProcessingRepository _documentProcessingRepository;

        public OcrArtifactReflectionService(
            IOcrArtifactRepository ocrArtifactRepository,
            IDocumentProcessingRepository documentProcessingRepository)
        {
            _ocrArtifactRepository = ocrArtifactRepository;
            _documentProcessingRepository = documentProcessingRepository;
        }

        public async Task<IReadOnlyList<OcrArtifactReflectionResult>> ReflectAsync(
            long docprocJobId,
            long ocrJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var artifacts = await _ocrArtifactRepository.ListByJobAsync(ocrJobId, defaultDbAlias);
            var results = new List<OcrArtifactReflectionResult>();

            foreach (var artifact in artifacts)
            {
                var id = await _documentProcessingRepository.CreateArtifactAsync(new DocumentProcessingArtifact
                {
                    DocprocJobId = docprocJobId,
                    ProcessorType = DocumentProcessingProcessors.Ocr,
                    ProcessorArtifactId = artifact.Id,
                    ArtifactType = artifact.ArtifactType,
                    ArtifactPath = artifact.ArtifactPath,
                    ArtifactHash = artifact.ArtifactHash,
                    SizeBytes = artifact.SizeBytes,
                    MimeType = artifact.MimeType,
                    AccessPolicy = "owner",
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);

                results.Add(new OcrArtifactReflectionResult
                {
                    Success = true,
                    DocprocArtifactId = id
                });
            }

            return results;
        }
    }

    public sealed class DocumentProcessingOcrWorkerCoordinator : IDocumentProcessingOcrWorkerCoordinator
    {
        private readonly IOcrJobWorker _ocrWorker;
        private readonly IDocumentProcessingRepository _documentProcessingRepository;
        private readonly IOcrArtifactReflectionService _artifactReflectionService;
        private readonly ILogger<DocumentProcessingOcrWorkerCoordinator> _logger;

        public DocumentProcessingOcrWorkerCoordinator(
            IOcrJobWorker ocrWorker,
            IDocumentProcessingRepository documentProcessingRepository,
            IOcrArtifactReflectionService artifactReflectionService,
            ILogger<DocumentProcessingOcrWorkerCoordinator> logger)
        {
            _ocrWorker = ocrWorker;
            _documentProcessingRepository = documentProcessingRepository;
            _artifactReflectionService = artifactReflectionService;
            _logger = logger;
        }

        public async Task<DocumentProcessingOcrWorkerCoordinatorResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var worker = await _ocrWorker.ExecuteNextAsync(defaultDbAlias, usuario, cancellationToken);
            if (worker.FinalStatus == "no_job")
            {
                return new DocumentProcessingOcrWorkerCoordinatorResult
                {
                    Success = true,
                    FinalStatus = worker.FinalStatus
                };
            }

            if (worker.OcrJobId <= 0)
            {
                return new DocumentProcessingOcrWorkerCoordinatorResult
                {
                    Success = false,
                    FinalStatus = worker.FinalStatus,
                    ErrorCode = worker.ErrorCode ?? "DOCPROC_OCR_WORKER_RESULT_INVALID",
                    ErrorMessage = worker.ErrorMessage ?? "El worker OCR no retorno un identificador de job valido."
                };
            }

            var docprocJob = await _documentProcessingRepository.GetJobByProcessorAsync(
                DocumentProcessingProcessors.Ocr,
                worker.OcrJobId,
                defaultDbAlias);

            if (docprocJob == null)
            {
                _logger.LogWarning(
                    "docproc_ocr_worker_orphan_result ocrJobId={OcrJobId} finalStatus={FinalStatus}",
                    worker.OcrJobId,
                    worker.FinalStatus);

                return new DocumentProcessingOcrWorkerCoordinatorResult
                {
                    Success = false,
                    OcrJobId = worker.OcrJobId,
                    FinalStatus = worker.FinalStatus,
                    ErrorCode = "DOCPROC_JOB_NOT_FOUND_FOR_OCR",
                    ErrorMessage = "No se encontro job Document Processing asociado al job OCR."
                };
            }

            var finalStatus = OcrProcessorStatusMapper.ToDocumentProcessingStatus(worker.FinalStatus);
            if (finalStatus is DocumentProcessingStatuses.Ready or DocumentProcessingStatuses.LowQuality)
            {
                await _artifactReflectionService.ReflectAsync(
                    docprocJob.Id,
                    worker.OcrJobId,
                    defaultDbAlias,
                    usuario,
                    cancellationToken);

                await _documentProcessingRepository.CompleteJobAsync(new DocumentProcessingJob
                {
                    Id = docprocJob.Id,
                    ProcessorType = DocumentProcessingProcessors.Ocr,
                    ProcessorJobId = worker.OcrJobId,
                    Status = finalStatus,
                    FinishedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);

                await _documentProcessingRepository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = docprocJob.Id,
                    EventType = "docproc_ocr_worker_completed",
                    EventStatus = finalStatus,
                    Message = worker.OcrJobId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);
            }
            else if (worker.FinalStatus is not "skipped")
            {
                await _documentProcessingRepository.FailJobAsync(
                    docprocJob.Id,
                    finalStatus,
                    worker.ErrorCode ?? "DOCPROC_OCR_WORKER_FAILED",
                    worker.ErrorMessage ?? "OCR no pudo procesar el documento en segundo plano.",
                    defaultDbAlias,
                    usuario);

                await _documentProcessingRepository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = docprocJob.Id,
                    EventType = "docproc_ocr_worker_failed",
                    EventStatus = finalStatus,
                    ErrorCode = worker.ErrorCode,
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);
            }

            _logger.LogInformation(
                "docproc_ocr_worker_synced docprocJobId={DocprocJobId} ocrJobId={OcrJobId} finalStatus={FinalStatus}",
                docprocJob.Id,
                worker.OcrJobId,
                finalStatus);

            return new DocumentProcessingOcrWorkerCoordinatorResult
            {
                Success = true,
                DocprocJobId = docprocJob.Id,
                OcrJobId = worker.OcrJobId,
                FinalStatus = finalStatus,
                ArtifactIds = worker.ArtifactIds
            };
        }
    }

    public sealed class DocumentProcessingOcrWorkerCoordinatorResult
    {
        public bool Success { get; set; }
        public long? DocprocJobId { get; set; }
        public long? OcrJobId { get; set; }
        public string FinalStatus { get; set; } = string.Empty;
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public IReadOnlyList<long> ArtifactIds { get; set; } = Array.Empty<long>();
    }

    public static class OcrProcessorStatusMapper
    {
        public static string ToDocumentProcessingStatus(string? ocrStatus)
        {
            return ocrStatus switch
            {
                OcrJobStatuses.Ready => DocumentProcessingStatuses.Ready,
                OcrJobStatuses.LowQuality => DocumentProcessingStatuses.LowQuality,
                OcrJobStatuses.Failed => DocumentProcessingStatuses.Failed,
                OcrJobStatuses.Queued => DocumentProcessingStatuses.Queued,
                OcrJobStatuses.Processing => DocumentProcessingStatuses.Processing,
                OcrJobStatuses.RetryPending => DocumentProcessingStatuses.RetryPending,
                OcrJobStatuses.Cancelled => DocumentProcessingStatuses.Cancelled,
                _ => DocumentProcessingStatuses.Failed
            };
        }
    }

    public static class OcrProcessorErrorMapper
    {
        public static DocumentProcessingError ToDocumentProcessingError(string? ocrErrorCode, string? userMessage)
        {
            return new DocumentProcessingError
            {
                Code = string.IsNullOrWhiteSpace(ocrErrorCode) ? "DOCPROC_OCR_FAILED" : ocrErrorCode,
                UserMessage = string.IsNullOrWhiteSpace(userMessage)
                    ? "El procesamiento OCR no finalizo correctamente."
                    : userMessage
            };
        }
    }

    internal static class DocumentProcessingCreateRequestExtensions
    {
        public static string OperationId(this DocumentProcessingCreateRequest request)
        {
            return request.Metadata != null
                && request.Metadata.TryGetValue("operationId", out var operationId)
                && !string.IsNullOrWhiteSpace(operationId)
                    ? operationId.Trim()
                    : string.Empty;
        }
    }

    internal static class DocumentProcessingSourceResolutionFactory
    {
        public static DocumentProcessingSourceResolution FromPath(string sourceType, string stableSourceId, string filePath)
        {
            var info = new FileInfo(filePath);
            return new DocumentProcessingSourceResolution
            {
                Success = true,
                SourceType = sourceType,
                StableSourceId = stableSourceId,
                InputFilePath = filePath,
                FileExtension = Path.GetExtension(filePath),
                DetectedMimeType = GuessMimeType(filePath),
                FileSizeBytes = info.Exists && info.Length >= 0 ? (ulong)info.Length : null
            };
        }

        public static DocumentProcessingSourceResolution Fail(string sourceType, string errorCode, string errorMessage)
        {
            return new DocumentProcessingSourceResolution
            {
                Success = false,
                SourceType = sourceType,
                StableSourceId = sourceType,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage
            };
        }

        private static string GuessMimeType(string filePath)
        {
            return Path.GetExtension(filePath).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".tif" or ".tiff" => "image/tiff",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".bmp" => "image/bmp",
                ".txt" => "text/plain",
                _ => "application/octet-stream"
            };
        }
    }
}
