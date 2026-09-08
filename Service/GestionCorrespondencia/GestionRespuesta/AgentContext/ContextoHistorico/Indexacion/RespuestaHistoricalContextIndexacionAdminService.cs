using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Backfill;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Incremental;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion
{
    public sealed class RespuestaHistoricalContextIndexacionAdminService : IRespuestaHistoricalContextIndexacionAdminService
    {
        private const int MaxBatchSize = 1000;
        private const int MaxReconcileRecords = 10000;
        private const int MaxRetryRecords = 500;

        private readonly IRespuestaHistoricalBackfillService _backfillService;
        private readonly IRespuestaHistoricalIncrementalService _incrementalService;
        private readonly IRespuestaHistoricalIndexOperationRepository _operationRepository;
        private readonly IRespuestaHistoricalContextEventRepository _eventRepository;
        private readonly IRespuestaHistoricalContextCheckpointRepository _checkpointRepository;
        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalDocumentExtractionAdminService _documentExtractionAdminService;
        private readonly ILogger<RespuestaHistoricalContextIndexacionAdminService> _logger;

        public RespuestaHistoricalContextIndexacionAdminService(
            IRespuestaHistoricalBackfillService backfillService,
            IRespuestaHistoricalIncrementalService incrementalService,
            IRespuestaHistoricalIndexOperationRepository operationRepository,
            IRespuestaHistoricalContextEventRepository eventRepository,
            IRespuestaHistoricalContextCheckpointRepository checkpointRepository,
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalDocumentExtractionAdminService documentExtractionAdminService,
            ILogger<RespuestaHistoricalContextIndexacionAdminService> logger)
        {
            _backfillService = backfillService;
            _incrementalService = incrementalService;
            _operationRepository = operationRepository;
            _eventRepository = eventRepository;
            _checkpointRepository = checkpointRepository;
            _documentIndexRepository = documentIndexRepository;
            _documentExtractionAdminService = documentExtractionAdminService;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> StartBackfillAsync(
            RespuestaHistoricalBackfillRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            var validation = ValidateMutableRequest(request.Force, request.Reason, context, request.BatchSize, MaxBatchSize);
            if (!validation.success)
            {
                return validation;
            }

            var operationId = CreateOperationId("backfill");
            var result = await _backfillService.RunBatchAsync(new RespuestaHistoricalBackfillOptions
            {
                OperationId = operationId,
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                TramiteDocumento = request.TramiteDocumento,
                DesdeIdRespuestaRadicado = request.DesdeIdRespuestaRadicado,
                HastaIdRespuestaRadicado = request.HastaIdRespuestaRadicado,
                BatchSize = Math.Clamp(request.BatchSize, 1, MaxBatchSize),
                MaxRegistros = Math.Clamp(request.BatchSize, 1, MaxBatchSize),
                DryRun = request.DryRun,
                Force = request.Force,
                Reason = request.Reason
            });

            return MapBackfillResult(result, context.RequestId, operationId, "backfill", request.DryRun, request.Force);
        }

        public async Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> ReindexAsync(
            RespuestaHistoricalReindexRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            if (request.IdRespuestaRadicado <= 0)
            {
                return Validation("idRespuestaRadicado", "IdRespuestaRadicado requerido", context.RequestId);
            }

            var validation = ValidateMutableRequest(request.Force, request.Reason, context, batchSize: 1, maxBatchSize: 1);
            if (!validation.success)
            {
                return validation;
            }

            var operationId = CreateOperationId("reindex");
            var result = await _backfillService.RunBatchAsync(new RespuestaHistoricalBackfillOptions
            {
                OperationId = operationId,
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                DesdeIdRespuestaRadicado = request.IdRespuestaRadicado - 1,
                HastaIdRespuestaRadicado = request.IdRespuestaRadicado,
                BatchSize = 1,
                MaxRegistros = 1,
                DryRun = false,
                Force = request.Force,
                Reason = request.Reason
            });

            if (result.success)
            {
                await _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
                {
                    operation_id = operationId,
                    event_type = "reindexed",
                    event_status = "processed",
                    id_respuesta_radicado = request.IdRespuestaRadicado,
                    payload_json = $"{{\"includeDocuments\":{request.IncludeDocuments.ToString().ToLowerInvariant()},\"includeAttachments\":{request.IncludeAttachments.ToString().ToLowerInvariant()}}}",
                    created_at = DateTime.UtcNow,
                    processed_at = DateTime.UtcNow
                }, context.DefaultDbAlias, context.RequestId);
            }

            return MapBackfillResult(result, context.RequestId, operationId, "reindex", dryRun: false, request.Force);
        }

        public async Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> ReconcileAsync(
            RespuestaHistoricalReconcileRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            if (!request.Desde.HasValue && !request.Hasta.HasValue
                && !request.DesdeIdRespuestaRadicado.HasValue && !request.HastaIdRespuestaRadicado.HasValue)
            {
                return Validation("rango", "Debe indicar ventana temporal o rango de IDs", context.RequestId);
            }

            var validation = ValidateMutableRequest(request.Force, request.Reason, context, request.MaxRegistros, MaxReconcileRecords);
            if (!validation.success)
            {
                return validation;
            }

            var operationId = CreateOperationId("reconciliation");
            var result = await _incrementalService.RunReconciliationBatchAsync(new RespuestaHistoricalReconciliationOptions
            {
                OperationId = operationId,
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                DesdeFechaRespuesta = request.Desde,
                HastaFechaRespuesta = request.Hasta,
                DesdeIdRespuestaRadicado = request.DesdeIdRespuestaRadicado,
                HastaIdRespuestaRadicado = request.HastaIdRespuestaRadicado,
                BatchSize = Math.Clamp(request.MaxRegistros, 1, MaxReconcileRecords),
                MaxRegistros = Math.Clamp(request.MaxRegistros, 1, MaxReconcileRecords),
                DryRun = request.DryRun,
                Force = request.Force,
                Reason = request.Reason
            });

            return MapIncrementalResult(result, context.RequestId, operationId, "reconciliation", request.DryRun, request.Force);
        }

        public async Task<AppResponses<RespuestaHistoricalIndexacionStatusResponseDto>> GetStatusAsync(
            RespuestaHistoricalIndexacionAdminContext context,
            RespuestaHistoricalIndexacionStatusRequestDto? request = null)
        {
            var operations = await _operationRepository.GetRecentAsync(50, context.DefaultDbAlias, context.RequestId);
            var checkpoints = await _checkpointRepository.GetRecentAsync(20, context.DefaultDbAlias, context.RequestId);
            var failedEvents = await _eventRepository.SearchFailedAsync(null, 50, context.DefaultDbAlias, context.RequestId);

            var operationRows = operations.data ?? [];
            var checkpoint = (checkpoints.data ?? [])
                .OrderByDescending(x => x.updated_at ?? x.created_at)
                .FirstOrDefault();

            var durations = operationRows
                .Where(x => x.started_at.HasValue && x.finished_at.HasValue)
                .Select(x => (long)(x.finished_at!.Value - x.started_at!.Value).TotalMilliseconds)
                .Where(x => x >= 0)
                .ToList();

            var response = new RespuestaHistoricalIndexacionStatusResponseDto
            {
                RequestId = context.RequestId,
                UltimoCheckpoint = new RespuestaHistoricalIndexacionCheckpointDto
                {
                    Current = FormatCheckpoint(checkpoint)
                },
                ModoActual = ResolveMode(operationRows),
                Capacidad = ResolveCapability(operationRows),
                OperacionesRecientes = operationRows.Count,
                Pendientes = operationRows.Count(x => x.operation_status is "accepted" or "running"),
                Fallidos = operationRows.Sum(x => x.failed_count) + (failedEvents.data?.Count ?? 0),
                Stale = operationRows.Sum(x => x.stale_count),
                LagIndexacion = checkpoint?.updated_at?.ToString("O"),
                DuracionPromedioMsPorLote = durations.Count == 0 ? 0 : (long)durations.Average(),
                RecentOperations = operationRows.Take(20).Select(MapOperationSummary).ToList(),
                RecentSanitizedErrors = (failedEvents.data ?? [])
                    .Where(x => !string.IsNullOrWhiteSpace(x.error_code))
                    .Select(x => x.error_code!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(20)
                    .ToList()
            };

            await PopulateDocumentStatusAsync(response, request, context);
            return Success(response, "OK", context.RequestId, "success");
        }

        public async Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> RetryFailedAsync(
            RespuestaHistoricalRetryFailedRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            if (string.Equals(request.Scope, "document_extraction", StringComparison.OrdinalIgnoreCase))
            {
                return await RetryDocumentExtractionAsync(request, context);
            }

            var validation = ValidateMutableRequest(request.Force, request.Reason, context, request.MaxRegistros, MaxRetryRecords);
            if (!validation.success)
            {
                return validation;
            }

            var failed = await _eventRepository.SearchFailedAsync(
                request.ErrorCode,
                Math.Clamp(request.MaxRegistros, 1, MaxRetryRecords),
                context.DefaultDbAlias,
                context.RequestId);

            if (!failed.success)
            {
                return Failure("retry_failed", context.RequestId, "CTX_HIST_RETRY_FAILED_QUERY", failed.message);
            }

            var operationId = CreateOperationId("retry");
            var response = new RespuestaHistoricalIndexacionOperationResponseDto
            {
                RequestId = context.RequestId,
                OperationId = operationId,
                Status = "completed",
                Mode = "retry_failed",
                Force = request.Force
            };

            foreach (var item in (failed.data ?? []).Where(x => x.id_respuesta_radicado.GetValueOrDefault() > 0))
            {
                var id = item.id_respuesta_radicado!.Value;
                var result = await _backfillService.RunBatchAsync(new RespuestaHistoricalBackfillOptions
                {
                    OperationId = operationId,
                    RequestId = context.RequestId,
                    DefaultDbAlias = context.DefaultDbAlias,
                    DesdeIdRespuestaRadicado = id - 1,
                    HastaIdRespuestaRadicado = id,
                    BatchSize = 1,
                    MaxRegistros = 1,
                    Force = request.Force,
                    Reason = request.Reason
                });

                response.Processed += result.success ? result.data.IndexedCount : 0;
                response.Skipped += result.success ? result.data.SkippedCount : 0;
                response.Failed += result.success ? result.data.FailedCount : 1;

                await _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
                {
                    operation_id = operationId,
                    event_type = "retry_failed",
                    event_status = result.success ? "processed" : "failed",
                    id_respuesta_radicado = id,
                    error_code = result.success ? null : "CTX_HIST_RETRY_FAILED",
                    error_message = result.success ? null : "Reintento fallido",
                    created_at = DateTime.UtcNow,
                    processed_at = DateTime.UtcNow
                }, context.DefaultDbAlias, context.RequestId);
            }

            return Success(response, "OK", context.RequestId, response.Failed > 0 ? "partial" : "success");
        }

        private async Task PopulateDocumentStatusAsync(
            RespuestaHistoricalIndexacionStatusResponseDto response,
            RespuestaHistoricalIndexacionStatusRequestDto? request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            if (request == null
                || (!request.IdRespuestaRadicado.HasValue
                    && !request.DesdeIdRespuestaRadicado.HasValue
                    && !request.HastaIdRespuestaRadicado.HasValue
                    && !request.StableSourceIds.Any(x => !string.IsNullOrWhiteSpace(x))))
            {
                return;
            }

            var statuses = NormalizeDocumentStatuses(request.Estados);
            AppResponses<List<RespuestaHistoricalDocumentIndexRecord>> result;
            if (request.StableSourceIds.Any(x => !string.IsNullOrWhiteSpace(x)))
            {
                result = await _documentIndexRepository.SearchByStableSourceIdsAsync(
                    request.StableSourceIds,
                    context.DefaultDbAlias,
                    context.RequestId);
            }
            else
            {
                var desde = request.IdRespuestaRadicado ?? request.DesdeIdRespuestaRadicado.GetValueOrDefault();
                var hasta = request.IdRespuestaRadicado ?? request.HastaIdRespuestaRadicado.GetValueOrDefault(desde);
                if (desde <= 0 || hasta < desde)
                {
                    return;
                }

                result = await _documentIndexRepository.SearchByRangeAsync(
                    desde,
                    hasta,
                    statuses,
                    Math.Clamp(request.MaxDocumentos, 1, 1000),
                    context.DefaultDbAlias,
                    context.RequestId);
            }

            var rows = (result.data ?? [])
                .Where(x => statuses.Count == 0 || statuses.Contains(x.extraction_status, StringComparer.OrdinalIgnoreCase))
                .Take(Math.Clamp(request.MaxDocumentos, 1, 1000))
                .ToList();

            response.Documentos = rows.Count;
            response.DocumentosPendientes = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.Pending);
            response.DocumentosListos = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.Ready);
            response.DocumentosFallidos = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.Failed);
            response.DocumentosPendientesOcr = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.PendingOcr);
            response.DocumentosNoSoportados = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.Unsupported);
            response.DocumentosOmitidos = Count(rows, RespuestaHistoricalDocumentExtractionStatuses.Skipped)
                + Count(rows, RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate);
            response.Fragmentos = rows.Sum(x => x.fragment_count.GetValueOrDefault());
            var persistedFragments = await _documentIndexRepository.CountFragmentsByDocumentContextIdsAsync(
                rows.Select(x => x.id).ToList(),
                context.DefaultDbAlias,
                context.RequestId);
            response.FragmentosPersistidos = persistedFragments.success ? persistedFragments.data : 0;
            response.DocumentosPorEstado = rows
                .GroupBy(x => x.extraction_status ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                .Select(x => new RespuestaHistoricalIndexacionDocumentStatusDto { Estado = x.Key, Total = x.Count() })
                .OrderBy(x => x.Estado, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private async Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> RetryDocumentExtractionAsync(
            RespuestaHistoricalRetryFailedRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            var maxRegistros = Math.Clamp(request.MaxRegistros, 1, 20);
            var extraction = await _documentExtractionAdminService.RunAsync(new RespuestaHistoricalDocumentExtractionRunRequestDto
            {
                DesdeIdRespuestaRadicado = request.DesdeIdRespuestaRadicado,
                HastaIdRespuestaRadicado = request.HastaIdRespuestaRadicado,
                StableSourceIds = request.StableSourceIds,
                Estados = [RespuestaHistoricalDocumentExtractionStatuses.Failed],
                MaxDocumentos = maxRegistros,
                BatchSize = maxRegistros,
                Force = request.Force,
                Reason = request.Reason
            }, context);

            var data = extraction.data ?? new RespuestaHistoricalDocumentExtractionRunResponseDto
            {
                RequestId = context.RequestId,
                OperationId = CreateOperationId("retry-doc")
            };

            var response = new RespuestaHistoricalIndexacionOperationResponseDto
            {
                RequestId = context.RequestId,
                OperationId = data.OperationId,
                Status = extraction.success ? data.Status : "failed",
                Mode = "retry_failed_document_extraction",
                Force = request.Force,
                Processed = data.Processed,
                Skipped = data.Skipped,
                Failed = data.Failed,
                Warnings = data.Warnings,
                Errors = extraction.errors?.OfType<AppError>().Select(x => x.Code ?? x.Message).ToList() ?? []
            };

            return extraction.success
                ? Success(response, "OK", context.RequestId, data.Failed > 0 ? "partial" : "success")
                : Failure(response, context.RequestId, response.Errors.FirstOrDefault() ?? "CTX_HIST_DOC_RETRY_FAILED", extraction.message);
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> MapBackfillResult(
            AppResponses<RespuestaHistoricalBackfillBatchResult> result,
            string requestId,
            string operationId,
            string mode,
            bool dryRun,
            bool force)
        {
            var data = result.data ?? new RespuestaHistoricalBackfillBatchResult { OperationId = operationId };
            var response = new RespuestaHistoricalIndexacionOperationResponseDto
            {
                RequestId = requestId,
                OperationId = string.IsNullOrWhiteSpace(data.OperationId) ? operationId : data.OperationId,
                Status = result.success ? "completed" : "failed",
                Mode = mode,
                DryRun = dryRun,
                Force = force,
                Processed = data.IndexedCount,
                Skipped = data.SkippedCount,
                Failed = data.FailedCount,
                Checkpoint = new RespuestaHistoricalIndexacionCheckpointDto
                {
                    Previous = data.FromId?.ToString(),
                    Current = data.LastIdRespuestaRadicado?.ToString()
                },
                Warnings = data.Warnings,
                Errors = result.errors?.OfType<AppError>().Select(x => x.Code ?? x.Message).ToList() ?? []
            };

            return result.success
                ? Success(response, "OK", requestId, data.MetaStatus)
                : Failure(response, requestId, response.Errors.FirstOrDefault() ?? "CTX_HIST_INDEX_FAILED", result.message);
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> MapIncrementalResult(
            AppResponses<RespuestaHistoricalIncrementalBatchResult> result,
            string requestId,
            string operationId,
            string mode,
            bool dryRun,
            bool force)
        {
            var data = result.data ?? new RespuestaHistoricalIncrementalBatchResult { OperationId = operationId };
            var response = new RespuestaHistoricalIndexacionOperationResponseDto
            {
                RequestId = requestId,
                OperationId = string.IsNullOrWhiteSpace(data.OperationId) ? operationId : data.OperationId,
                Status = result.success ? "completed" : "failed",
                Mode = mode,
                DryRun = dryRun,
                Force = force,
                Processed = data.UpdatedCount,
                Skipped = data.SkippedSameHashCount,
                Failed = data.FailedCount,
                Stale = data.ReconciledCount,
                Checkpoint = new RespuestaHistoricalIndexacionCheckpointDto
                {
                    Previous = data.PreviousCheckpointId?.ToString() ?? data.PreviousCheckpointUpdatedAt?.ToString("O"),
                    Current = data.NewCheckpointId?.ToString() ?? data.NewCheckpointUpdatedAt?.ToString("O")
                },
                Warnings = data.Warnings,
                Errors = result.errors?.OfType<AppError>().Select(x => x.Code ?? x.Message).ToList() ?? []
            };

            return result.success
                ? Success(response, "OK", requestId, data.MetaStatus)
                : Failure(response, requestId, response.Errors.FirstOrDefault() ?? "CTX_HIST_INDEX_FAILED", result.message);
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> ValidateMutableRequest(
            bool force,
            string? reason,
            RespuestaHistoricalIndexacionAdminContext context,
            int batchSize,
            int maxBatchSize)
        {
            if (string.IsNullOrWhiteSpace(context.DefaultDbAlias))
            {
                return Validation("defaulalias", "DefaultDbAlias requerido", context.RequestId);
            }

            if (context.UsuarioId <= 0)
            {
                return Validation("usuarioid", "UsuarioId requerido", context.RequestId);
            }

            if (force && string.IsNullOrWhiteSpace(reason))
            {
                return Validation("reason", "Reason requerido cuando force=true", context.RequestId);
            }

            if (batchSize <= 0 || batchSize > maxBatchSize)
            {
                return Validation("limite", $"El limite debe estar entre 1 y {maxBatchSize}", context.RequestId);
            }

            return Success(new RespuestaHistoricalIndexacionOperationResponseDto { RequestId = context.RequestId }, "OK", context.RequestId, "valid");
        }

        private static RespuestaHistoricalIndexacionOperationSummaryDto MapOperationSummary(
            RespuestaHistoricalIndexOperationRecord record)
        {
            return new RespuestaHistoricalIndexacionOperationSummaryDto
            {
                OperationId = record.operation_id,
                Mode = record.operation_type,
                Status = record.operation_status,
                DryRun = record.dry_run,
                Force = record.force,
                Processed = record.processed_count,
                Failed = record.failed_count,
                StartedAt = record.started_at,
                FinishedAt = record.finished_at
            };
        }

        private static string ResolveMode(IReadOnlyCollection<RespuestaHistoricalIndexOperationRecord> operations)
        {
            return operations.OrderByDescending(x => x.started_at ?? x.created_at).FirstOrDefault()?.operation_type switch
            {
                "reconciliation" => "reconciliation",
                "incremental" => "by_updated_at",
                _ => "by_id"
            };
        }

        private static string ResolveCapability(IReadOnlyCollection<RespuestaHistoricalIndexOperationRecord> operations)
        {
            return ResolveMode(operations) == "reconciliation" ? "reconciliation" : "insert_only";
        }

        private static string? FormatCheckpoint(RespuestaHistoricalContextCheckpointRecord? checkpoint)
        {
            if (checkpoint == null)
            {
                return null;
            }

            return checkpoint.last_id_respuesta_radicado?.ToString()
                ?? checkpoint.last_source_updated_at?.ToString("O")
                ?? checkpoint.last_event_id?.ToString();
        }

        private static List<string> NormalizeDocumentStatuses(IReadOnlyCollection<string> statuses)
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                RespuestaHistoricalDocumentExtractionStatuses.Pending,
                RespuestaHistoricalDocumentExtractionStatuses.Failed,
                RespuestaHistoricalDocumentExtractionStatuses.Ready,
                RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                RespuestaHistoricalDocumentExtractionStatuses.Unsupported,
                RespuestaHistoricalDocumentExtractionStatuses.Skipped,
                RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate
            };

            return statuses
                .Where(x => allowed.Contains(x))
                .Select(x => x.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static int Count(
            IReadOnlyCollection<RespuestaHistoricalDocumentIndexRecord> rows,
            string status)
        {
            return rows.Count(x => string.Equals(x.extraction_status, status, StringComparison.OrdinalIgnoreCase));
        }

        private static string CreateOperationId(string mode)
        {
            return $"ctx-hist-index-{mode}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..60];
        }

        private static AppResponses<T> Success<T>(T data, string message, string requestId, string status)
        {
            return new AppResponses<T>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = status, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure("validation", requestId, "CTX_HIST_INDEX_INVALID_REQUEST", message, field);
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> Failure(
            string mode,
            string requestId,
            string code,
            string? message,
            string? field = null)
        {
            return Failure(new RespuestaHistoricalIndexacionOperationResponseDto
            {
                RequestId = requestId,
                Mode = mode,
                Status = "rejected",
                Errors = [code]
            }, requestId, code, message, field);
        }

        private static AppResponses<RespuestaHistoricalIndexacionOperationResponseDto> Failure(
            RespuestaHistoricalIndexacionOperationResponseDto data,
            string requestId,
            string code,
            string? message,
            string? field = null)
        {
            var safeMessage = Sanitize(message);
            return new AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>
            {
                success = false,
                message = $"{safeMessage}. Code={code}. RequestId={requestId}",
                data = data,
                meta = new AppMeta { Status = "failed", RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = "Indexacion",
                        Code = code,
                        Field = field ?? "contextoHistoricoIndexacion",
                        Message = safeMessage,
                        UserMessage = "No fue posible ejecutar la operacion administrativa de contexto historico."
                    }
                ]
            };
        }

        private static string Sanitize(string? detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return "Detalle no disponible";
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
    }
}
