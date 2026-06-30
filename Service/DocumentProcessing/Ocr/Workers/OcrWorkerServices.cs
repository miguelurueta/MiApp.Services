using System.Text.Json;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Ocr.Workers
{
    public interface IOcrJobQueueService
    {
        Task<OcrQueuedJob?> CreateQueuedJobAsync(
            CreateOcrQueueJobRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<OcrQueuedJob>> GetPendingAsync(
            string defaultDbAlias,
            int maxBatchSize,
            CancellationToken cancellationToken = default);

        Task<bool> RetryAsync(
            OcrRetryRequest request,
            CancellationToken cancellationToken = default);

        Task<bool> CancelAsync(
            OcrCancelRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrJobWorker
    {
        Task<OcrWorkerExecutionResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);

        Task<OcrWorkerExecutionResult> ExecuteJobAsync(
            long ocrJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrJobProcessor
    {
        Task<OcrWorkerExecutionResult> ProcessAsync(
            OcrWorkerExecutionRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOcrOperationalReportService
    {
        Task<OcrOperationalReport> GetReportAsync(
            OcrOperationalReportRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OcrDeferredJobProcessor : IOcrJobProcessor
    {
        public Task<OcrWorkerExecutionResult> ProcessAsync(
            OcrWorkerExecutionRequest request,
            CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new OcrWorkerExecutionResult
            {
                OcrJobId = request.OcrJobId,
                FinalStatus = OcrJobStatuses.Failed,
                ErrorCode = "OCR_PROCESSOR_NOT_CONFIGURED",
                ErrorMessage = "El motor OCR base aun no esta registrado para ejecucion asincrona.",
                Duration = TimeSpan.Zero
            });
        }
    }

    public sealed class OcrJobQueueService : IOcrJobQueueService
    {
        private readonly IOcrJobRepository _jobRepository;
        private readonly ILogger<OcrJobQueueService> _logger;

        public OcrJobQueueService(
            IOcrJobRepository jobRepository,
            ILogger<OcrJobQueueService> logger)
        {
            _jobRepository = jobRepository;
            _logger = logger;
        }

        public async Task<OcrQueuedJob?> CreateQueuedJobAsync(
            CreateOcrQueueJobRequest request,
            CancellationToken cancellationToken = default)
        {
            var validationError = ValidateCreate(request);
            if (validationError != null)
            {
                _logger.LogWarning(
                    "ocr_job_queue_rejected operationId={OperationId} stableSourceId={StableSourceId} errorCode={ErrorCode}",
                    request?.OperationId,
                    request?.StableSourceId,
                    validationError);
                return null;
            }

            var job = new OcrJob
            {
                OperationId = request.OperationId.Trim(),
                StableSourceId = request.StableSourceId.Trim(),
                InputFilePath = request.InputFilePath.Trim(),
                InputFileHash = request.InputFileHash,
                InputFileSizeBytes = request.InputFileSizeBytes,
                ProfileConfigId = request.ProfileConfigId,
                Provider = request.Provider.Trim(),
                Status = OcrJobStatuses.Queued,
                AttemptCount = 0,
                SelectedConfigJson = request.SelectedConfigJson,
                CreatedAt = DateTime.UtcNow
            };

            var jobId = await _jobRepository.CreateQueuedJobAsync(
                job,
                request.DefaultDbAlias,
                NormalizeUser(request.Usuario));
            job.Id = jobId;

            _logger.LogInformation(
                "ocr_job_queued operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} provider={Provider} priority={Priority}",
                job.OperationId,
                job.StableSourceId,
                jobId,
                job.Provider,
                request.Priority);

            return ToQueuedJob(job);
        }

        public async Task<IReadOnlyList<OcrQueuedJob>> GetPendingAsync(
            string defaultDbAlias,
            int maxBatchSize,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Array.Empty<OcrQueuedJob>();
            }

            var jobs = await _jobRepository.ListPendingAsync(defaultDbAlias, Math.Max(1, maxBatchSize));
            return jobs.Select(ToQueuedJob).ToList();
        }

        public async Task<bool> RetryAsync(
            OcrRetryRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null
                || request.OcrJobId <= 0
                || string.IsNullOrWhiteSpace(request.Reason)
                || string.IsNullOrWhiteSpace(request.RequestedBy)
                || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return false;
            }

            var changed = await _jobRepository.ScheduleRetryAsync(
                request.OcrJobId,
                request.Reason,
                request.ForceRetryReady,
                request.DefaultDbAlias,
                request.RequestedBy);

            if (changed)
            {
                _logger.LogWarning(
                    "ocr_job_retry_scheduled ocrJobId={OcrJobId} requestedBy={RequestedBy} forceRetryReady={ForceRetryReady} reason={Reason}",
                    request.OcrJobId,
                    request.RequestedBy,
                    request.ForceRetryReady,
                    request.Reason);
            }

            return changed;
        }

        public async Task<bool> CancelAsync(
            OcrCancelRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null
                || request.OcrJobId <= 0
                || string.IsNullOrWhiteSpace(request.Reason)
                || string.IsNullOrWhiteSpace(request.RequestedBy)
                || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return false;
            }

            var changed = await _jobRepository.CancelAsync(
                request.OcrJobId,
                request.Reason,
                request.DefaultDbAlias,
                request.RequestedBy);

            if (changed)
            {
                _logger.LogInformation(
                    "ocr_job_cancelled ocrJobId={OcrJobId} requestedBy={RequestedBy} reason={Reason}",
                    request.OcrJobId,
                    request.RequestedBy,
                    request.Reason);
            }

            return changed;
        }

        private static string? ValidateCreate(CreateOcrQueueJobRequest request)
        {
            if (request == null)
            {
                return "OCR_QUEUE_REQUEST_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return "OCR_QUEUE_OPERATION_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return "OCR_QUEUE_SOURCE_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.InputFilePath))
            {
                return "OCR_QUEUE_INPUT_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.Provider))
            {
                return "OCR_QUEUE_PROVIDER_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return "OCR_QUEUE_ALIAS_REQUIRED";
            }

            return null;
        }

        private static OcrQueuedJob ToQueuedJob(OcrJob job)
        {
            return new OcrQueuedJob
            {
                OcrJobId = job.Id,
                OperationId = job.OperationId,
                StableSourceId = job.StableSourceId,
                Status = job.Status,
                Provider = job.Provider,
                ProfileKey = TryReadProfileKey(job.SelectedConfigJson),
                AttemptCount = job.AttemptCount,
                CreatedAt = job.CreatedAt,
                LastAttemptAt = job.StartedAt,
                SelectedConfigJson = job.SelectedConfigJson
            };
        }

        private static string NormalizeUser(string? usuario)
        {
            return string.IsNullOrWhiteSpace(usuario) ? "system" : usuario.Trim();
        }

        internal static string? TryReadProfileKey(string? selectedConfigJson)
        {
            if (string.IsNullOrWhiteSpace(selectedConfigJson))
            {
                return null;
            }

            try
            {
                using var doc = JsonDocument.Parse(selectedConfigJson);
                return doc.RootElement.TryGetProperty("ProfileKey", out var profileKey)
                    ? profileKey.GetString()
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    public sealed class OcrJobWorker : IOcrJobWorker
    {
        private readonly IOcrJobRepository _jobRepository;
        private readonly IOcrJobProcessor _processor;
        private readonly ILogger<OcrJobWorker> _logger;

        public OcrJobWorker(
            IOcrJobRepository jobRepository,
            IOcrJobProcessor processor,
            ILogger<OcrJobWorker> logger)
        {
            _jobRepository = jobRepository;
            _processor = processor;
            _logger = logger;
        }

        public async Task<OcrWorkerExecutionResult> ExecuteNextAsync(
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var jobs = await _jobRepository.ListPendingAsync(defaultDbAlias, maxBatchSize: 1);
            var job = jobs.FirstOrDefault();
            if (job == null)
            {
                return new OcrWorkerExecutionResult { FinalStatus = "no_job" };
            }

            return await ExecuteResolvedJobAsync(job, defaultDbAlias, usuario, cancellationToken);
        }

        public async Task<OcrWorkerExecutionResult> ExecuteJobAsync(
            long ocrJobId,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken = default)
        {
            var job = await _jobRepository.GetByIdAsync(ocrJobId, defaultDbAlias);
            if (job == null)
            {
                return new OcrWorkerExecutionResult
                {
                    OcrJobId = ocrJobId,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = "OCR_JOB_NOT_FOUND",
                    ErrorMessage = "No se encontro el job OCR solicitado."
                };
            }

            return await ExecuteResolvedJobAsync(job, defaultDbAlias, usuario, cancellationToken);
        }

        private async Task<OcrWorkerExecutionResult> ExecuteResolvedJobAsync(
            OcrJob job,
            string defaultDbAlias,
            string usuario,
            CancellationToken cancellationToken)
        {
            var started = await _jobRepository.TryStartAsync(job, defaultDbAlias, usuario);
            if (!started)
            {
                _logger.LogInformation(
                    "ocr_job_start_skipped ocrJobId={OcrJobId} operationId={OperationId} status={Status}",
                    job.Id,
                    job.OperationId,
                    job.Status);

                return new OcrWorkerExecutionResult
                {
                    OcrJobId = job.Id,
                    FinalStatus = "skipped",
                    ErrorCode = "OCR_JOB_START_SKIPPED",
                    ErrorMessage = "El job OCR no estaba en estado ejecutable."
                };
            }

            _logger.LogInformation(
                "ocr_job_started operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} attemptCount={AttemptCount}",
                job.OperationId,
                job.StableSourceId,
                job.Id,
                job.AttemptCount + 1);

            try
            {
                var result = await _processor.ProcessAsync(new OcrWorkerExecutionRequest
                {
                    OcrJobId = job.Id,
                    OperationId = job.OperationId,
                    StableSourceId = job.StableSourceId,
                    InputFilePath = job.InputFilePath,
                    InputFileHash = job.InputFileHash,
                    InputFileSizeBytes = job.InputFileSizeBytes,
                    Provider = job.Provider,
                    ProfileConfigId = job.ProfileConfigId,
                    SelectedConfigJson = job.SelectedConfigJson,
                    DefaultDbAlias = defaultDbAlias,
                    Usuario = usuario,
                    CancellationToken = cancellationToken
                }, cancellationToken);

                var finished = new OcrJob
                {
                    Id = job.Id,
                    Status = NormalizeFinalStatus(result.FinalStatus),
                    MeanConfidence = result.MeanConfidence,
                    TextLength = result.TextLength,
                    PageCount = result.PageCount,
                    FinishedAt = DateTime.UtcNow
                };

                if (finished.Status == OcrJobStatuses.Ready || finished.Status == OcrJobStatuses.LowQuality)
                {
                    await _jobRepository.CompleteAsync(finished, defaultDbAlias, usuario);
                    _logger.LogInformation(
                        "ocr_job_completed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} finalStatus={FinalStatus} durationMs={DurationMs}",
                        job.OperationId,
                        job.StableSourceId,
                        job.Id,
                        finished.Status,
                        result.Duration.TotalMilliseconds);
                }
                else
                {
                    finished.ErrorCode = string.IsNullOrWhiteSpace(result.ErrorCode) ? "OCR_WORKER_FAILED" : result.ErrorCode;
                    finished.ErrorMessage = result.ErrorMessage;
                    await _jobRepository.FailAsync(finished, defaultDbAlias, usuario);
                    _logger.LogWarning(
                        "ocr_job_failed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} errorCode={ErrorCode} durationMs={DurationMs}",
                        job.OperationId,
                        job.StableSourceId,
                        job.Id,
                        finished.ErrorCode,
                        result.Duration.TotalMilliseconds);
                }

                return result;
            }
            catch (Exception ex)
            {
                await _jobRepository.FailAsync(new OcrJob
                {
                    Id = job.Id,
                    Status = OcrJobStatuses.Failed,
                    ErrorCode = "OCR_WORKER_EXCEPTION",
                    ErrorMessage = "Fallo tecnico durante ejecucion OCR.",
                    FinishedAt = DateTime.UtcNow
                }, defaultDbAlias, usuario);

                _logger.LogError(
                    ex,
                    "ocr_job_failed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} errorCode={ErrorCode}",
                    job.OperationId,
                    job.StableSourceId,
                    job.Id,
                    "OCR_WORKER_EXCEPTION");

                return new OcrWorkerExecutionResult
                {
                    OcrJobId = job.Id,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = "OCR_WORKER_EXCEPTION",
                    ErrorMessage = "Fallo tecnico durante ejecucion OCR."
                };
            }
        }

        private static string NormalizeFinalStatus(string? finalStatus)
        {
            return finalStatus switch
            {
                OcrJobStatuses.Ready => OcrJobStatuses.Ready,
                OcrJobStatuses.LowQuality => OcrJobStatuses.LowQuality,
                _ => OcrJobStatuses.Failed
            };
        }
    }

    public sealed class OcrOperationalReportService : IOcrOperationalReportService
    {
        private readonly IOcrJobRepository _jobRepository;

        public OcrOperationalReportService(IOcrJobRepository jobRepository)
        {
            _jobRepository = jobRepository;
        }

        public async Task<OcrOperationalReport> GetReportAsync(
            OcrOperationalReportRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return new OcrOperationalReport { GeneratedAt = DateTime.UtcNow };
            }

            var jobs = await _jobRepository.QueryOperationalAsync(
                request.DefaultDbAlias,
                request.DateFrom,
                request.DateTo,
                request.Status,
                request.Provider,
                request.ProfileKey,
                request.ErrorCode,
                request.OperationId,
                request.StableSourceId);

            return new OcrOperationalReport
            {
                Total = jobs.Count,
                StatusSummary = BuildStatusSummary(jobs),
                ErrorsByCode = jobs
                    .Where(j => !string.IsNullOrWhiteSpace(j.ErrorCode))
                    .GroupBy(j => j.ErrorCode!)
                    .Select(g => new OcrErrorSummary
                    {
                        ErrorCode = g.Key,
                        Count = g.Count(),
                        LastErrorMessage = g.OrderByDescending(j => j.UpdatedAt ?? j.FinishedAt ?? j.CreatedAt).FirstOrDefault()?.ErrorMessage
                    })
                    .OrderByDescending(x => x.Count)
                    .ThenBy(x => x.ErrorCode)
                    .ToList(),
                ByProvider = jobs
                    .GroupBy(j => string.IsNullOrWhiteSpace(j.Provider) ? "unknown" : j.Provider)
                    .Select(g => new OcrProviderSummary { Provider = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count)
                    .ThenBy(x => x.Provider)
                    .ToList(),
                ByProfile = jobs
                    .GroupBy(j => OcrJobQueueService.TryReadProfileKey(j.SelectedConfigJson) ?? "unknown")
                    .Select(g => new OcrProfileSummary { ProfileKey = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count)
                    .ThenBy(x => x.ProfileKey)
                    .ToList(),
                AverageDurationMs = CalculateAverageDurationMs(jobs),
                LargeDocuments = jobs.Count(j => j.InputFileSizeBytes.HasValue
                    && j.InputFileSizeBytes.Value >= request.LargeDocumentThresholdBytes),
                GeneratedAt = DateTime.UtcNow
            };
        }

        private static OcrStatusSummary BuildStatusSummary(IReadOnlyList<OcrJob> jobs)
        {
            return new OcrStatusSummary
            {
                Queued = Count(jobs, OcrJobStatuses.Queued),
                Processing = Count(jobs, OcrJobStatuses.Processing),
                Ready = Count(jobs, OcrJobStatuses.Ready),
                Failed = Count(jobs, OcrJobStatuses.Failed),
                LowQuality = Count(jobs, OcrJobStatuses.LowQuality),
                RetryPending = Count(jobs, OcrJobStatuses.RetryPending),
                Cancelled = Count(jobs, OcrJobStatuses.Cancelled)
            };
        }

        private static int Count(IReadOnlyList<OcrJob> jobs, string status)
        {
            return jobs.Count(j => string.Equals(j.Status, status, StringComparison.OrdinalIgnoreCase));
        }

        private static double? CalculateAverageDurationMs(IReadOnlyList<OcrJob> jobs)
        {
            var durations = jobs
                .Where(j => j.StartedAt.HasValue && j.FinishedAt.HasValue)
                .Select(j => (j.FinishedAt!.Value - j.StartedAt!.Value).TotalMilliseconds)
                .Where(ms => ms >= 0)
                .ToList();

            return durations.Count == 0 ? null : durations.Average();
        }
    }
}
