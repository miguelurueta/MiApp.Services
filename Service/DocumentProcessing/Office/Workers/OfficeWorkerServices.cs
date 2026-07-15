using System.Diagnostics;
using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Office;
using MiApp.Models.Models.DocumentProcessing.Office;
using MiApp.Repository.Repositorio.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Artifacts;
using MiApp.Services.Service.DocumentProcessing.Office.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Conversion;
using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.DocumentProcessing.Office.Quality;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.DocumentProcessing.Office.Workers
{
    public interface IOfficeJobQueueService
    {
        Task<OfficeQueueJobResult> QueueAsync(
            OfficeQueueJobRequest request,
            CancellationToken cancellationToken = default);

        Task<OfficeRetryResult> ScheduleRetryAsync(
            OfficeRetryRequest request,
            CancellationToken cancellationToken = default);

        Task<OfficeCancelResult> CancelAsync(
            OfficeCancelRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeJobWorker
    {
        Task<OfficeWorkerExecutionResult> ExecuteNextAsync(
            OfficeWorkerExecutionRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeJobProcessor
    {
        Task<OfficeWorkerExecutionResult> ProcessAsync(
            OfficeJobProcessorRequest request,
            CancellationToken cancellationToken = default);
    }

    public interface IOfficeOperationalReportService
    {
        Task<OfficeOperationalReport> GetReportAsync(
            OfficeOperationalReportRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<OfficeJobStatusItem>> GetPendingAsync(
            OfficePendingJobsRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeJobQueueService : IOfficeJobQueueService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private readonly IOfficeConfigurationResolver _configurationResolver;
        private readonly IOfficeJobRepository _jobRepository;
        private readonly ILogger<OfficeJobQueueService> _logger;

        public OfficeJobQueueService(
            IOfficeConfigurationResolver configurationResolver,
            IOfficeJobRepository jobRepository,
            ILogger<OfficeJobQueueService> logger)
        {
            _configurationResolver = configurationResolver;
            _jobRepository = jobRepository;
            _logger = logger;
        }

        public async Task<OfficeQueueJobResult> QueueAsync(
            OfficeQueueJobRequest request,
            CancellationToken cancellationToken = default)
        {
            var validation = ValidateQueue(request);
            if (validation != null)
            {
                return QueueFailed(request, validation, "Solicitud Office incompleta.");
            }

            var resolved = await _configurationResolver.ResolveAsync(new ResolveOfficeConfigurationRequestDto
            {
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                FileExtension = request.FileExtension,
                RequestedProfileKey = request.RequestedProfileKey,
                FileSizeBytes = request.InputFileSizeBytes,
                DefaultDbAlias = request.DefaultDbAlias,
                Metadata = request.Metadata
            }, cancellationToken);

            if (!resolved.Success || resolved.Snapshot == null)
            {
                return QueueFailed(
                    request,
                    resolved.ErrorCode ?? OfficeErrorCodes.ProfileNotFound,
                    resolved.UserMessage ?? "No fue posible resolver perfil Office.");
            }

            ApplyRequestedOutputPolicy(request, resolved.Snapshot);

            var job = new OfficeJob
            {
                OperationId = request.OperationId.Trim(),
                StableSourceId = request.StableSourceId.Trim(),
                InputFilePath = request.InputFilePath.Trim(),
                InputFileHash = request.InputFileHash,
                InputFileSizeBytes = request.InputFileSizeBytes,
                ProfileConfigId = resolved.ProfileConfigId,
                Provider = resolved.Provider,
                Status = OfficeJobStatuses.Queued,
                AttemptCount = 0,
                SelectedConfigJson = JsonSerializer.Serialize(resolved.Snapshot, JsonOptions),
                CreatedAt = DateTime.UtcNow
            };

            var officeJobId = await _jobRepository.CreateQueuedJobAsync(
                job,
                request.DefaultDbAlias,
                NormalizeUser(request.Usuario));

            _logger.LogInformation(
                "office_job_queued operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} docprocJobId={DocprocJobId} provider={Provider}",
                request.OperationId,
                request.StableSourceId,
                officeJobId,
                request.DocprocJobId,
                resolved.Provider);

            return new OfficeQueueJobResult
            {
                Success = true,
                OfficeJobId = officeJobId,
                DocprocJobId = request.DocprocJobId,
                Status = OfficeJobStatuses.Queued
            };
        }

        public async Task<OfficeRetryResult> ScheduleRetryAsync(
            OfficeRetryRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null
                || request.OfficeJobId <= 0
                || string.IsNullOrWhiteSpace(request.Reason)
                || string.IsNullOrWhiteSpace(request.RequestedBy)
                || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return new OfficeRetryResult
                {
                    ErrorCode = "OFFICE_RETRY_REQUEST_INVALID",
                    UserMessage = "Solicitud de retry Office invalida."
                };
            }

            var changed = await _jobRepository.ScheduleRetryAsync(
                request.OfficeJobId,
                request.Reason,
                request.ForceRetryReady,
                request.DefaultDbAlias,
                request.RequestedBy);

            if (changed)
            {
                _logger.LogWarning(
                    "office_job_retry_scheduled officeJobId={OfficeJobId} requestedBy={RequestedBy} forceRetryReady={ForceRetryReady} reason={Reason}",
                    request.OfficeJobId,
                    request.RequestedBy,
                    request.ForceRetryReady,
                    request.Reason);
            }

            return new OfficeRetryResult
            {
                Success = changed,
                ErrorCode = changed ? null : "OFFICE_RETRY_NOT_ALLOWED",
                UserMessage = changed ? null : "El estado actual no permite retry Office."
            };
        }

        public async Task<OfficeCancelResult> CancelAsync(
            OfficeCancelRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null
                || request.OfficeJobId <= 0
                || string.IsNullOrWhiteSpace(request.Reason)
                || string.IsNullOrWhiteSpace(request.RequestedBy)
                || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return new OfficeCancelResult
                {
                    ErrorCode = "OFFICE_CANCEL_REQUEST_INVALID",
                    UserMessage = "Solicitud de cancelacion Office invalida."
                };
            }

            var changed = await _jobRepository.CancelAsync(
                request.OfficeJobId,
                request.Reason,
                request.DefaultDbAlias,
                request.RequestedBy);

            if (changed)
            {
                _logger.LogInformation(
                    "office_job_cancelled officeJobId={OfficeJobId} requestedBy={RequestedBy} reason={Reason}",
                    request.OfficeJobId,
                    request.RequestedBy,
                    request.Reason);
            }

            return new OfficeCancelResult
            {
                Success = changed,
                ErrorCode = changed ? null : "OFFICE_CANCEL_NOT_ALLOWED",
                UserMessage = changed ? null : "Solo se pueden cancelar jobs Office queued o retry_pending."
            };
        }

        private static string? ValidateQueue(OfficeQueueJobRequest request)
        {
            if (request == null)
            {
                return "OFFICE_QUEUE_REQUEST_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.OperationId))
            {
                return "OFFICE_QUEUE_OPERATION_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return "OFFICE_QUEUE_SOURCE_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.InputFilePath))
            {
                return "OFFICE_QUEUE_INPUT_REQUIRED";
            }

            if (string.IsNullOrWhiteSpace(request.FileExtension))
            {
                return OfficeErrorCodes.UnsupportedExtension;
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return "OFFICE_QUEUE_ALIAS_REQUIRED";
            }

            return null;
        }

        private static OfficeQueueJobResult QueueFailed(
            OfficeQueueJobRequest request,
            string errorCode,
            string userMessage)
        {
            return new OfficeQueueJobResult
            {
                Success = false,
                DocprocJobId = request?.DocprocJobId,
                Status = OfficeJobStatuses.Failed,
                ErrorCode = errorCode,
                UserMessage = userMessage
            };
        }

        private static string NormalizeUser(string? usuario)
        {
            return string.IsNullOrWhiteSpace(usuario) ? "system" : usuario.Trim();
        }

        private static void ApplyRequestedOutputPolicy(
            OfficeQueueJobRequest request,
            OfficeConfigurationSnapshotDto snapshot)
        {
            if (request.RequestedOutput == null || request.RequestedOutput.Count == 0)
            {
                return;
            }

            if (!request.RequestedOutput.Any(IsConvertedDocumentOutput))
            {
                snapshot.OutputDocumentMode = "none";
            }
        }

        private static bool IsConvertedDocumentOutput(string? output)
        {
            var normalized = (output ?? string.Empty).Trim().ToLowerInvariant();
            return normalized is "pdf"
                or "pdfa"
                or "docx"
                or "converted_pdf"
                or "converted_pdfa"
                or "converted_docx"
                or "office_pdf"
                or "office_pdfa";
        }
    }

    public sealed class OfficeJobWorker : IOfficeJobWorker
    {
        private readonly IOfficeJobRepository _jobRepository;
        private readonly IOfficeJobProcessor _processor;
        private readonly ILogger<OfficeJobWorker> _logger;

        public OfficeJobWorker(
            IOfficeJobRepository jobRepository,
            IOfficeJobProcessor processor,
            ILogger<OfficeJobWorker> logger)
        {
            _jobRepository = jobRepository;
            _processor = processor;
            _logger = logger;
        }

        public async Task<OfficeWorkerExecutionResult> ExecuteNextAsync(
            OfficeWorkerExecutionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return new OfficeWorkerExecutionResult
                {
                    FinalStatus = OfficeJobStatuses.Failed,
                    ErrorCode = "OFFICE_WORKER_ALIAS_REQUIRED",
                    ErrorMessage = "DefaultDbAlias requerido para worker Office."
                };
            }

            var jobs = await _jobRepository.ListPendingAsync(request.DefaultDbAlias, Math.Max(1, request.MaxJobs));
            var items = new List<OfficeJobStatusItem>();
            var result = new OfficeWorkerExecutionResult();

            foreach (var job in jobs.Take(Math.Max(1, request.MaxJobs)))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var started = await _jobRepository.TryStartAsync(job, request.DefaultDbAlias, request.Usuario);
                if (!started)
                {
                    continue;
                }

                result.PickedCount++;
                _logger.LogInformation(
                    "office_job_started operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} attemptCount={AttemptCount}",
                    job.OperationId,
                    job.StableSourceId,
                    job.Id,
                    job.AttemptCount + 1);

                var processed = await _processor.ProcessAsync(new OfficeJobProcessorRequest
                {
                    OfficeJobId = job.Id,
                    OperationId = job.OperationId,
                    StableSourceId = job.StableSourceId,
                    InputFilePath = job.InputFilePath,
                    InputFileHash = job.InputFileHash,
                    InputFileSizeBytes = job.InputFileSizeBytes,
                    FileExtension = Path.GetExtension(job.InputFilePath),
                    Provider = job.Provider,
                    ProfileConfigId = job.ProfileConfigId,
                    SelectedConfigJson = job.SelectedConfigJson,
                    DefaultDbAlias = request.DefaultDbAlias,
                    Usuario = request.Usuario
                }, cancellationToken);

                result.OfficeJobId ??= processed.OfficeJobId;
                result.FinalStatus = processed.FinalStatus;
                result.ErrorCode = processed.ErrorCode;
                result.ErrorMessage = processed.ErrorMessage;
                result.Duration += processed.Duration;
                result.ArtifactIds = result.ArtifactIds.Concat(processed.ArtifactIds).ToList();
                result.CompletedCount += processed.CompletedCount;
                result.FailedCount += processed.FailedCount;
                items.AddRange(processed.Items);
            }

            result.Items = items;
            if (result.PickedCount == 0)
            {
                result.FinalStatus = "no_job";
            }

            return result;
        }
    }

    public sealed class OfficeJobProcessor : IOfficeJobProcessor
    {
        private readonly IOfficeJobRepository _jobRepository;
        private readonly IOfficeTextExtractor _textExtractor;
        private readonly IOfficeTextQualityEvaluator _qualityEvaluator;
        private readonly IOfficeArtifactStore _artifactStore;
        private readonly IOfficeTextChunkService _chunkService;
        private readonly IOfficeDocumentConversionService _conversionService;
        private readonly ILogger<OfficeJobProcessor> _logger;

        public OfficeJobProcessor(
            IOfficeJobRepository jobRepository,
            IOfficeTextExtractor textExtractor,
            IOfficeTextQualityEvaluator qualityEvaluator,
            IOfficeArtifactStore artifactStore,
            IOfficeTextChunkService chunkService,
            IOfficeDocumentConversionService conversionService,
            ILogger<OfficeJobProcessor> logger)
        {
            _jobRepository = jobRepository;
            _textExtractor = textExtractor;
            _qualityEvaluator = qualityEvaluator;
            _artifactStore = artifactStore;
            _chunkService = chunkService;
            _conversionService = conversionService;
            _logger = logger;
        }

        public async Task<OfficeWorkerExecutionResult> ProcessAsync(
            OfficeJobProcessorRequest request,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();
            try
            {
                var snapshot = ReadSnapshot(request.SelectedConfigJson);
                var extraction = await _textExtractor.ExtractAsync(new OfficeTextExtractionRequest
                {
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    RequestId = request.RequestId ?? request.OperationId,
                    FilePath = request.InputFilePath,
                    Extension = ResolveExtension(request),
                    MaxChars = Math.Max(1, snapshot?.MaxChars ?? 120_000),
                    EnableLegacyConversion = snapshot?.EnableLegacyConversion ?? false,
                    MaxConvertedFileBytes = snapshot?.MaxConvertedFileBytes
                }, cancellationToken);

                if (!extraction.Success)
                {
                    return await FailAsync(request, extraction.TerminalStatus, extraction.ErrorCode ?? OfficeErrorCodes.ExtractionFailed, extraction.ErrorMessage ?? "Extraccion Office fallo.", stopwatch);
                }

                var quality = _qualityEvaluator.Evaluate(new OfficeTextQualityRequest
                {
                    Text = extraction.Text,
                    FileExtension = ResolveExtension(request)
                });
                if (!quality.IsValid)
                {
                    return await FailAsync(request, OfficeJobStatuses.LowQuality, quality.ErrorCode ?? OfficeErrorCodes.TextQualityLow, quality.ErrorMessage ?? "Calidad de texto Office insuficiente.", stopwatch);
                }

                var artifact = await _artifactStore.StoreAsync(new OfficeArtifactStoreRequest
                {
                    OfficeJobId = request.OfficeJobId,
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    ArtifactType = OfficeArtifactTypes.PlainText,
                    Content = extraction.Text,
                    FileName = "plain_text.txt",
                    Context = "DOCUMENT_PROCESSING",
                    RetentionPolicy = snapshot?.ArtifactPolicy ?? "default",
                    MimeType = "text/plain",
                    DefaultDbAlias = request.DefaultDbAlias,
                    Usuario = request.Usuario
                }, cancellationToken);

                if (!artifact.Success || artifact.Artifact?.ArtifactId == null)
                {
                    return await FailAsync(request, OfficeJobStatuses.Failed, artifact.ErrorCode ?? OfficeErrorCodes.ArtifactWriteFailed, artifact.ErrorMessage ?? "No fue posible persistir artefacto Office.", stopwatch);
                }

                var chunks = await _chunkService.ChunkAsync(
                    request.OfficeJobId,
                    artifact.Artifact.ArtifactId.Value,
                    extraction.Text,
                    request.DefaultDbAlias,
                    request.Usuario,
                    cancellationToken);

                if (!chunks.Success)
                {
                    return await FailAsync(request, OfficeJobStatuses.Failed, chunks.ErrorCode ?? "OFFICE_CHUNK_FAILED", chunks.ErrorMessage ?? "No fue posible segmentar texto Office.", stopwatch);
                }

                var artifactIds = new List<long> { artifact.Artifact.ArtifactId.Value };
                var conversionArtifacts = await CreateConversionArtifactsAsync(request, snapshot, stopwatch, cancellationToken);
                if (!conversionArtifacts.Success)
                {
                    return await FailAsync(
                        request,
                        conversionArtifacts.Status,
                        conversionArtifacts.ErrorCode ?? OfficeErrorCodes.ConversionFailed,
                        conversionArtifacts.ErrorMessage ?? "No fue posible generar artefactos de conversion Office.",
                        stopwatch);
                }

                artifactIds.AddRange(conversionArtifacts.ArtifactIds);

                await _jobRepository.CompleteAsync(new OfficeJob
                {
                    Id = request.OfficeJobId,
                    Status = OfficeJobStatuses.Ready,
                    TextLength = extraction.Text.Length,
                    PageCount = extraction.PageCount ?? extraction.SheetCount,
                    FinishedAt = DateTime.UtcNow
                }, request.DefaultDbAlias, request.Usuario);

                stopwatch.Stop();
                _logger.LogInformation(
                    "office_job_completed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} artifactId={ArtifactId} chunkCount={ChunkCount} durationMs={DurationMs}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    artifact.Artifact.ArtifactId.Value,
                    chunks.ChunkCount,
                    stopwatch.ElapsedMilliseconds);

                return new OfficeWorkerExecutionResult
                {
                    OfficeJobId = request.OfficeJobId,
                    PickedCount = 1,
                    CompletedCount = 1,
                    FinalStatus = OfficeJobStatuses.Ready,
                    Duration = stopwatch.Elapsed,
                    ArtifactIds = artifactIds,
                    Items = new[]
                    {
                        ToStatusItem(request, OfficeJobStatuses.Ready, chunks.ChunkCount)
                    }
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "office_job_failed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} errorCode={ErrorCode}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OfficeJobId,
                    "OFFICE_WORKER_EXCEPTION");

                return await FailAsync(request, OfficeJobStatuses.Failed, "OFFICE_WORKER_EXCEPTION", "Fallo tecnico durante ejecucion Office.", stopwatch);
            }
        }

        private async Task<OfficeWorkerExecutionResult> FailAsync(
            OfficeJobProcessorRequest request,
            string status,
            string errorCode,
            string errorMessage,
            Stopwatch stopwatch)
        {
            await _jobRepository.FailAsync(new OfficeJob
            {
                Id = request.OfficeJobId,
                Status = NormalizeFailureStatus(status),
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                FinishedAt = DateTime.UtcNow
            }, request.DefaultDbAlias, request.Usuario);

            stopwatch.Stop();
            _logger.LogWarning(
                "office_job_failed operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} errorCode={ErrorCode} finalStatus={FinalStatus} durationMs={DurationMs}",
                request.OperationId,
                request.StableSourceId,
                request.OfficeJobId,
                errorCode,
                status,
                stopwatch.ElapsedMilliseconds);

            return new OfficeWorkerExecutionResult
            {
                OfficeJobId = request.OfficeJobId,
                PickedCount = 1,
                FailedCount = 1,
                FinalStatus = NormalizeFailureStatus(status),
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                Duration = stopwatch.Elapsed,
                Items = new[] { ToStatusItem(request, NormalizeFailureStatus(status), 0, errorCode, errorMessage) }
            };
        }

        private async Task<OfficeConversionArtifactsResult> CreateConversionArtifactsAsync(
            OfficeJobProcessorRequest request,
            OfficeConfigurationSnapshotDto? snapshot,
            Stopwatch stopwatch,
            CancellationToken cancellationToken)
        {
            var mode = NormalizeOutputDocumentMode(snapshot?.OutputDocumentMode);
            if (mode == "none")
            {
                return OfficeConversionArtifactsResult.Ok(Array.Empty<long>());
            }

            var conversion = await _conversionService.ConvertAsync(new OfficeConversionRequest
            {
                OfficeJobId = request.OfficeJobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                InputFilePath = request.InputFilePath,
                InputExtension = ResolveExtension(request),
                OutputDocumentMode = mode,
                ArtifactsRoot = snapshot?.ArtifactsRoot ?? string.Empty,
                Provider = request.Provider,
                ConverterExecutablePath = snapshot?.LibreOfficeExecutablePath ?? string.Empty,
                TimeoutSeconds = Math.Max(1, snapshot?.TimeoutSeconds ?? 60)
            }, cancellationToken);

            if (!conversion.Success)
            {
                return OfficeConversionArtifactsResult.Fail(
                    conversion.Status,
                    conversion.ErrorCode ?? OfficeErrorCodes.ConversionFailed,
                    conversion.ErrorMessage ?? "Conversion Office fallo.");
            }

            var artifactIds = new List<long>();
            if (!string.IsNullOrWhiteSpace(conversion.OutputFilePath) && File.Exists(conversion.OutputFilePath))
            {
                var outputArtifact = await _artifactStore.StoreAsync(new OfficeArtifactStoreRequest
                {
                    OfficeJobId = request.OfficeJobId,
                    OperationId = request.OperationId,
                    StableSourceId = request.StableSourceId,
                    ArtifactType = mode == "pdfa" ? OfficeArtifactTypes.ConvertedPdfa : OfficeArtifactTypes.ConvertedPdf,
                    SourceFilePath = conversion.OutputFilePath,
                    FileName = Path.GetFileName(conversion.OutputFilePath),
                    Context = "DOCUMENT_PROCESSING",
                    RetentionPolicy = snapshot?.ArtifactPolicy ?? "default",
                    MimeType = conversion.OutputMimeType ?? "application/pdf",
                    DefaultDbAlias = request.DefaultDbAlias,
                    Usuario = request.Usuario
                }, cancellationToken);

                if (!outputArtifact.Success || outputArtifact.Artifact?.ArtifactId == null)
                {
                    return OfficeConversionArtifactsResult.Fail(
                        OfficeJobStatuses.Failed,
                        outputArtifact.ErrorCode ?? OfficeErrorCodes.ArtifactWriteFailed,
                        outputArtifact.ErrorMessage ?? "No fue posible persistir PDF/PDF-A Office.");
                }

                artifactIds.Add(outputArtifact.Artifact.ArtifactId.Value);
            }

            await StoreOptionalArtifactAsync(request, snapshot, artifactIds, conversion.ManifestPath, OfficeArtifactTypes.ConversionManifest, "manifest.json", "application/json", cancellationToken);
            await StoreOptionalArtifactAsync(request, snapshot, artifactIds, conversion.StdoutLogPath, OfficeArtifactTypes.ConversionStdoutLog, "stdout.log", "text/plain", cancellationToken);
            await StoreOptionalArtifactAsync(request, snapshot, artifactIds, conversion.StderrLogPath, OfficeArtifactTypes.ConversionStderrLog, "stderr.log", "text/plain", cancellationToken);
            await StoreOptionalArtifactAsync(request, snapshot, artifactIds, conversion.PdfaValidationReportPath, OfficeArtifactTypes.PdfaValidationReport, "pdfa-validation-report.txt", "text/plain", cancellationToken);

            _logger.LogInformation(
                "office_conversion_artifacts_created operationId={OperationId} stableSourceId={StableSourceId} officeJobId={OfficeJobId} outputDocumentMode={OutputDocumentMode} artifactCount={ArtifactCount} durationMs={DurationMs}",
                request.OperationId,
                request.StableSourceId,
                request.OfficeJobId,
                mode,
                artifactIds.Count,
                stopwatch.ElapsedMilliseconds);

            return OfficeConversionArtifactsResult.Ok(artifactIds);
        }

        private async Task StoreOptionalArtifactAsync(
            OfficeJobProcessorRequest request,
            OfficeConfigurationSnapshotDto? snapshot,
            List<long> artifactIds,
            string? sourceFilePath,
            string artifactType,
            string fileName,
            string mimeType,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
            {
                return;
            }

            var stored = await _artifactStore.StoreAsync(new OfficeArtifactStoreRequest
            {
                OfficeJobId = request.OfficeJobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                ArtifactType = artifactType,
                SourceFilePath = sourceFilePath,
                FileName = fileName,
                Context = "DOCUMENT_PROCESSING",
                RetentionPolicy = snapshot?.ArtifactPolicy ?? "default",
                MimeType = mimeType,
                DefaultDbAlias = request.DefaultDbAlias,
                Usuario = request.Usuario
            }, cancellationToken);

            if (stored.Success && stored.Artifact?.ArtifactId != null)
            {
                artifactIds.Add(stored.Artifact.ArtifactId.Value);
            }
        }

        private static OfficeConfigurationSnapshotDto? ReadSnapshot(string? json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            try
            {
                return JsonSerializer.Deserialize<OfficeConfigurationSnapshotDto>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static string ResolveExtension(OfficeJobProcessorRequest request)
        {
            var extension = string.IsNullOrWhiteSpace(request.FileExtension)
                ? Path.GetExtension(request.InputFilePath)
                : request.FileExtension;

            return extension.StartsWith(".", StringComparison.Ordinal) ? extension[1..] : extension;
        }

        private static string NormalizeFailureStatus(string? status)
        {
            return status switch
            {
                OfficeJobStatuses.Unsupported => OfficeJobStatuses.Unsupported,
                OfficeJobStatuses.LowQuality => OfficeJobStatuses.LowQuality,
                OfficeJobStatuses.ConverterUnavailable => OfficeJobStatuses.ConverterUnavailable,
                OfficeJobStatuses.ConversionFailed => OfficeJobStatuses.ConversionFailed,
                _ => OfficeJobStatuses.Failed
            };
        }

        private static string NormalizeOutputDocumentMode(string? mode)
        {
            return string.IsNullOrWhiteSpace(mode)
                ? "none"
                : mode.Trim().ToLowerInvariant();
        }

        private static OfficeJobStatusItem ToStatusItem(
            OfficeJobProcessorRequest request,
            string status,
            int chunkCount,
            string? errorCode = null,
            string? errorMessage = null)
        {
            return new OfficeJobStatusItem
            {
                OfficeJobId = request.OfficeJobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                Status = status,
                Provider = request.Provider,
                FileExtension = ResolveExtension(request),
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                TextChunkCount = chunkCount,
                FinishedAt = DateTime.UtcNow
            };
        }
    }

    internal sealed class OfficeConversionArtifactsResult
    {
        public bool Success { get; set; }
        public string Status { get; set; } = OfficeJobStatuses.Ready;
        public IReadOnlyList<long> ArtifactIds { get; set; } = Array.Empty<long>();
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }

        public static OfficeConversionArtifactsResult Ok(IReadOnlyList<long> artifactIds)
        {
            return new OfficeConversionArtifactsResult
            {
                Success = true,
                ArtifactIds = artifactIds
            };
        }

        public static OfficeConversionArtifactsResult Fail(string status, string errorCode, string errorMessage)
        {
            return new OfficeConversionArtifactsResult
            {
                Success = false,
                Status = status,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage
            };
        }
    }

    public sealed class OfficeOperationalReportService : IOfficeOperationalReportService
    {
        private readonly IOfficeJobRepository _jobRepository;
        private readonly IOfficeTextChunkRepository _chunkRepository;

        public OfficeOperationalReportService(
            IOfficeJobRepository jobRepository,
            IOfficeTextChunkRepository chunkRepository)
        {
            _jobRepository = jobRepository;
            _chunkRepository = chunkRepository;
        }

        public async Task<OfficeOperationalReport> GetReportAsync(
            OfficeOperationalReportRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return new OfficeOperationalReport { GeneratedAt = DateTime.UtcNow };
            }

            var jobs = await _jobRepository.QueryOperationalAsync(
                request.DefaultDbAlias,
                request.DateFrom,
                request.DateTo,
                request.Status,
                request.Provider,
                request.ErrorCode,
                request.OperationId,
                request.StableSourceId);

            var chunkCounts = await CountChunksAsync(jobs, request.DefaultDbAlias, cancellationToken);
            return new OfficeOperationalReport
            {
                Total = jobs.Count,
                StatusSummary = BuildStatusSummary(jobs),
                ErrorsByCode = jobs
                    .Where(j => !string.IsNullOrWhiteSpace(j.ErrorCode))
                    .GroupBy(j => j.ErrorCode!)
                    .Select(g => new OfficeErrorSummary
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
                    .Select(g => new OfficeProviderSummary { Provider = g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count)
                    .ThenBy(x => x.Provider)
                    .ToList(),
                ByExtension = jobs
                    .GroupBy(j => NormalizeExtension(Path.GetExtension(j.InputFilePath)))
                    .Select(g => new OfficeExtensionSummary { Extension = string.IsNullOrWhiteSpace(g.Key) ? "unknown" : g.Key, Count = g.Count() })
                    .OrderByDescending(x => x.Count)
                    .ThenBy(x => x.Extension)
                    .ToList(),
                AverageDurationMs = CalculateAverageDurationMs(jobs),
                LargeDocuments = jobs.Count(j => j.InputFileSizeBytes.HasValue && j.InputFileSizeBytes.Value >= request.LargeDocumentThresholdBytes),
                TextChunkCount = chunkCounts.Values.Sum(),
                GeneratedAt = DateTime.UtcNow
            };
        }

        public async Task<IReadOnlyList<OfficeJobStatusItem>> GetPendingAsync(
            OfficePendingJobsRequest request,
            CancellationToken cancellationToken = default)
        {
            if (request == null || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return Array.Empty<OfficeJobStatusItem>();
            }

            var jobs = await _jobRepository.ListPendingAsync(request.DefaultDbAlias, Math.Max(1, request.MaxBatchSize));
            var chunkCounts = await CountChunksAsync(jobs, request.DefaultDbAlias, cancellationToken);
            return jobs.Select(job => ToStatusItem(job, chunkCounts)).ToList();
        }

        private async Task<Dictionary<long, int>> CountChunksAsync(
            IReadOnlyList<OfficeJob> jobs,
            string defaultDbAlias,
            CancellationToken cancellationToken)
        {
            var counts = new Dictionary<long, int>();
            foreach (var job in jobs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                counts[job.Id] = await _chunkRepository.CountByOfficeJobAsync(job.Id, defaultDbAlias);
            }

            return counts;
        }

        private static OfficeStatusSummary BuildStatusSummary(IReadOnlyList<OfficeJob> jobs)
        {
            return new OfficeStatusSummary
            {
                Queued = Count(jobs, OfficeJobStatuses.Queued),
                Processing = Count(jobs, OfficeJobStatuses.Processing),
                Ready = Count(jobs, OfficeJobStatuses.Ready),
                Failed = Count(jobs, OfficeJobStatuses.Failed),
                RetryPending = Count(jobs, OfficeJobStatuses.RetryPending),
                Cancelled = Count(jobs, OfficeJobStatuses.Cancelled),
                Unsupported = Count(jobs, OfficeJobStatuses.Unsupported),
                LowQuality = Count(jobs, OfficeJobStatuses.LowQuality),
                ConverterUnavailable = Count(jobs, OfficeJobStatuses.ConverterUnavailable),
                ConversionFailed = Count(jobs, OfficeJobStatuses.ConversionFailed)
            };
        }

        private static int Count(IReadOnlyList<OfficeJob> jobs, string status)
        {
            return jobs.Count(j => string.Equals(j.Status, status, StringComparison.OrdinalIgnoreCase));
        }

        private static double? CalculateAverageDurationMs(IReadOnlyList<OfficeJob> jobs)
        {
            var durations = jobs
                .Where(j => j.StartedAt.HasValue && j.FinishedAt.HasValue)
                .Select(j => (j.FinishedAt!.Value - j.StartedAt!.Value).TotalMilliseconds)
                .Where(ms => ms >= 0)
                .ToList();

            return durations.Count == 0 ? null : durations.Average();
        }

        private static OfficeJobStatusItem ToStatusItem(
            OfficeJob job,
            IReadOnlyDictionary<long, int> chunkCounts)
        {
            return new OfficeJobStatusItem
            {
                OfficeJobId = job.Id,
                OperationId = job.OperationId,
                StableSourceId = job.StableSourceId,
                Status = job.Status,
                Provider = job.Provider,
                FileExtension = NormalizeExtension(Path.GetExtension(job.InputFilePath)),
                AttemptCount = job.AttemptCount,
                ErrorCode = job.ErrorCode,
                ErrorMessage = job.ErrorMessage,
                TextChunkCount = chunkCounts.TryGetValue(job.Id, out var count) ? count : 0,
                CreatedAt = job.CreatedAt,
                StartedAt = job.StartedAt,
                FinishedAt = job.FinishedAt
            };
        }

        private static string NormalizeExtension(string extension)
        {
            var normalized = extension.Trim().ToLowerInvariant();
            return normalized.StartsWith(".", StringComparison.Ordinal) ? normalized[1..] : normalized;
        }
    }
}
