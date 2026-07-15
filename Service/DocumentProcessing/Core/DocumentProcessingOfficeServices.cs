using MiApp.Models.Models.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.DocumentProcessing.Office.Workers;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Core
{
    public interface IOfficeDocumentProcessorAdapter
    {
        Task<OfficeProcessorAdapterResult> ProcessAsync(
            OfficeProcessorAdapterRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeArtifactReflectionService
    {
        Task<IReadOnlyList<OfficeArtifactReflectionResult>> ReflectAsync(
            long docprocJobId,
            long officeJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public interface IDocumentProcessingOfficeWorkerCoordinator
    {
        Task<DocumentProcessingOfficeWorkerCoordinatorResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeProcessorAdapterRequest
    {
        public long DocprocJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string FileExtension { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? FileSizeBytes { get; set; }
        public string? RequestedProfileKey { get; set; }
        public IReadOnlyList<string> RequestedOutput { get; set; } = Array.Empty<string>();
        public IReadOnlyDictionary<string, string>? Metadata { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public int? UsuarioId { get; set; }
    }

    public sealed class OfficeProcessorAdapterResult
    {
        public long DocprocJobId { get; set; }
        public long? OfficeJobId { get; set; }
        public string ProcessorType { get; set; } = DocumentProcessingProcessors.Office;
        public string Status { get; set; } = DocumentProcessingStatuses.Failed;
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeArtifactReflectionResult
    {
        public bool Success { get; set; }
        public long? DocprocArtifactId { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeDocumentProcessorAdapter : IOfficeDocumentProcessorAdapter
    {
        private readonly IOfficeJobQueueService _queueService;

        public OfficeDocumentProcessorAdapter(IOfficeJobQueueService queueService)
        {
            _queueService = queueService;
        }

        public async Task<OfficeProcessorAdapterResult> ProcessAsync(
            OfficeProcessorAdapterRequest request,
            CancellationToken cancellationToken = default)
        {
            var queued = await _queueService.QueueAsync(new OfficeQueueJobRequest
            {
                OperationId = request.OperationId,
                DocprocJobId = request.DocprocJobId,
                StableSourceId = request.StableSourceId,
                InputFilePath = request.InputFilePath,
                InputFileHash = request.InputFileHash,
                InputFileSizeBytes = request.FileSizeBytes,
                FileExtension = request.FileExtension,
                RequestedProfileKey = request.RequestedProfileKey,
                RequestedOutput = request.RequestedOutput,
                DefaultDbAlias = request.DefaultDbAlias,
                Usuario = request.Usuario,
                UsuarioId = request.UsuarioId,
                Metadata = request.Metadata == null ? null : new Dictionary<string, string>(request.Metadata)
            }, cancellationToken);

            if (!queued.Success || !queued.OfficeJobId.HasValue)
            {
                return new OfficeProcessorAdapterResult
                {
                    DocprocJobId = request.DocprocJobId,
                    Status = DocumentProcessingStatuses.Failed,
                    ErrorCode = queued.ErrorCode ?? "DOCPROC_OFFICE_QUEUE_FAILED",
                    ErrorMessage = queued.UserMessage ?? "No fue posible encolar el job Office."
                };
            }

            return new OfficeProcessorAdapterResult
            {
                DocprocJobId = request.DocprocJobId,
                OfficeJobId = queued.OfficeJobId,
                Status = DocumentProcessingStatuses.Queued
            };
        }
    }

    public sealed class OfficeArtifactReflectionService : IOfficeArtifactReflectionService
    {
        private readonly IOfficeArtifactRepository _officeArtifactRepository;
        private readonly IDocumentProcessingRepository _documentProcessingRepository;

        public OfficeArtifactReflectionService(
            IOfficeArtifactRepository officeArtifactRepository,
            IDocumentProcessingRepository documentProcessingRepository)
        {
            _officeArtifactRepository = officeArtifactRepository;
            _documentProcessingRepository = documentProcessingRepository;
        }

        public async Task<IReadOnlyList<OfficeArtifactReflectionResult>> ReflectAsync(
            long docprocJobId,
            long officeJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var artifacts = await _officeArtifactRepository.ListByJobAsync(officeJobId, defaultDbAlias);
            var results = new List<OfficeArtifactReflectionResult>();

            foreach (var artifact in artifacts)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var id = await _documentProcessingRepository.CreateArtifactAsync(new DocumentProcessingArtifact
                {
                    DocprocJobId = docprocJobId,
                    ProcessorType = DocumentProcessingProcessors.Office,
                    ProcessorArtifactId = artifact.Id,
                    ArtifactType = artifact.ArtifactType,
                    ArtifactPath = artifact.ArtifactPath,
                    ArtifactHash = artifact.ArtifactHash,
                    SizeBytes = artifact.SizeBytes,
                    MimeType = artifact.MimeType,
                    AccessPolicy = "owner",
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);

                results.Add(new OfficeArtifactReflectionResult
                {
                    Success = true,
                    DocprocArtifactId = id
                });
            }

            return results;
        }
    }

    public sealed class DocumentProcessingOfficeWorkerCoordinator : IDocumentProcessingOfficeWorkerCoordinator
    {
        private readonly IOfficeJobWorker _officeWorker;
        private readonly IDocumentProcessingRepository _documentProcessingRepository;
        private readonly IOfficeArtifactReflectionService _artifactReflectionService;
        private readonly ILogger<DocumentProcessingOfficeWorkerCoordinator> _logger;

        public DocumentProcessingOfficeWorkerCoordinator(
            IOfficeJobWorker officeWorker,
            IDocumentProcessingRepository documentProcessingRepository,
            IOfficeArtifactReflectionService artifactReflectionService,
            ILogger<DocumentProcessingOfficeWorkerCoordinator> logger)
        {
            _officeWorker = officeWorker;
            _documentProcessingRepository = documentProcessingRepository;
            _artifactReflectionService = artifactReflectionService;
            _logger = logger;
        }

        public async Task<DocumentProcessingOfficeWorkerCoordinatorResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var worker = await _officeWorker.ExecuteNextAsync(new OfficeWorkerExecutionRequest
            {
                DefaultDbAlias = defaultDbAlias,
                Usuario = usuario,
                MaxJobs = 1
            }, cancellationToken);

            if (worker.FinalStatus == "no_job")
            {
                return new DocumentProcessingOfficeWorkerCoordinatorResult
                {
                    Success = true,
                    FinalStatus = worker.FinalStatus
                };
            }

            if (!worker.OfficeJobId.HasValue || worker.OfficeJobId.Value <= 0)
            {
                return new DocumentProcessingOfficeWorkerCoordinatorResult
                {
                    Success = false,
                    FinalStatus = worker.FinalStatus,
                    ErrorCode = worker.ErrorCode ?? "DOCPROC_OFFICE_WORKER_RESULT_INVALID",
                    ErrorMessage = worker.ErrorMessage ?? "El worker Office no retorno job valido."
                };
            }

            var docprocJob = await _documentProcessingRepository.GetJobByProcessorAsync(
                DocumentProcessingProcessors.Office,
                worker.OfficeJobId.Value,
                defaultDbAlias);

            if (docprocJob == null)
            {
                _logger.LogWarning(
                    "docproc_office_worker_orphan_result officeJobId={OfficeJobId} finalStatus={FinalStatus}",
                    worker.OfficeJobId,
                    worker.FinalStatus);

                return new DocumentProcessingOfficeWorkerCoordinatorResult
                {
                    Success = false,
                    OfficeJobId = worker.OfficeJobId,
                    FinalStatus = worker.FinalStatus,
                    ErrorCode = "DOCPROC_JOB_NOT_FOUND_FOR_OFFICE",
                    ErrorMessage = "No se encontro job Document Processing asociado al job Office."
                };
            }

            var finalStatus = OfficeProcessorStatusMapper.ToDocumentProcessingStatus(worker.FinalStatus);
            if (finalStatus == DocumentProcessingStatuses.Ready)
            {
                await _artifactReflectionService.ReflectAsync(
                    docprocJob.Id,
                    worker.OfficeJobId.Value,
                    defaultDbAlias,
                    usuario,
                    cancellationToken);

                await _documentProcessingRepository.CompleteJobAsync(new DocumentProcessingJob
                {
                    Id = docprocJob.Id,
                    ProcessorType = DocumentProcessingProcessors.Office,
                    ProcessorJobId = worker.OfficeJobId,
                    Status = finalStatus,
                    FinishedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);

                await _documentProcessingRepository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = docprocJob.Id,
                    EventType = "docproc_office_worker_completed",
                    EventStatus = finalStatus,
                    Message = worker.OfficeJobId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);
            }
            else if (worker.FinalStatus is not "skipped")
            {
                await _documentProcessingRepository.FailJobAsync(
                    docprocJob.Id,
                    finalStatus,
                    worker.ErrorCode ?? "DOCPROC_OFFICE_WORKER_FAILED",
                    worker.ErrorMessage ?? "Office no pudo procesar el documento en segundo plano.",
                    defaultDbAlias,
                    usuario);

                await _documentProcessingRepository.CreateEventAsync(new DocumentProcessingEvent
                {
                    DocprocJobId = docprocJob.Id,
                    EventType = "docproc_office_worker_failed",
                    EventStatus = finalStatus,
                    ErrorCode = worker.ErrorCode,
                    CreatedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);
            }

            _logger.LogInformation(
                "docproc_office_worker_synced docprocJobId={DocprocJobId} officeJobId={OfficeJobId} finalStatus={FinalStatus}",
                docprocJob.Id,
                worker.OfficeJobId,
                finalStatus);

            return new DocumentProcessingOfficeWorkerCoordinatorResult
            {
                Success = true,
                DocprocJobId = docprocJob.Id,
                OfficeJobId = worker.OfficeJobId,
                FinalStatus = finalStatus,
                ArtifactIds = worker.ArtifactIds
            };
        }
    }

    public sealed class DocumentProcessingOfficeWorkerCoordinatorResult
    {
        public bool Success { get; set; }
        public long? DocprocJobId { get; set; }
        public long? OfficeJobId { get; set; }
        public string FinalStatus { get; set; } = string.Empty;
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public IReadOnlyList<long> ArtifactIds { get; set; } = Array.Empty<long>();
    }

    public static class OfficeProcessorStatusMapper
    {
        public static string ToDocumentProcessingStatus(string? officeStatus)
        {
            return officeStatus switch
            {
                OfficeJobStatuses.Ready => DocumentProcessingStatuses.Ready,
                OfficeJobStatuses.LowQuality => DocumentProcessingStatuses.LowQuality,
                OfficeJobStatuses.Unsupported => DocumentProcessingStatuses.Unsupported,
                OfficeJobStatuses.Queued => DocumentProcessingStatuses.Queued,
                OfficeJobStatuses.Processing => DocumentProcessingStatuses.Processing,
                OfficeJobStatuses.RetryPending => DocumentProcessingStatuses.RetryPending,
                OfficeJobStatuses.Cancelled => DocumentProcessingStatuses.Cancelled,
                _ => DocumentProcessingStatuses.Failed
            };
        }
    }
}
