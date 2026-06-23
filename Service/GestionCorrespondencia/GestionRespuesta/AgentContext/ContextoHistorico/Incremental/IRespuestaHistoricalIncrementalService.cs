using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Incremental
{
    public interface IRespuestaHistoricalIncrementalService
    {
        Task<AppResponses<RespuestaHistoricalIncrementalBatchResult>> RunIncrementalBatchAsync(
            RespuestaHistoricalIncrementalOptions options);

        Task<AppResponses<RespuestaHistoricalIncrementalBatchResult>> RunReconciliationBatchAsync(
            RespuestaHistoricalReconciliationOptions options);
    }

    public sealed class RespuestaHistoricalIncrementalService : IRespuestaHistoricalIncrementalService
    {
        private readonly IRespuestaHistoricalIncrementalSourceRepository _incrementalSourceRepository;
        private readonly IRespuestaHistoricalBackfillSourceRepository _documentSourceRepository;
        private readonly IRespuestaHistoricalContextIndexRepository _contextIndexRepository;
        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalContextEventRepository _eventRepository;
        private readonly IRespuestaHistoricalIndexOperationRepository _operationRepository;
        private readonly IRespuestaHistoricalContextCheckpointRepository _checkpointRepository;
        private readonly ILogger<RespuestaHistoricalIncrementalService> _logger;

        public RespuestaHistoricalIncrementalService(
            IRespuestaHistoricalIncrementalSourceRepository incrementalSourceRepository,
            IRespuestaHistoricalBackfillSourceRepository documentSourceRepository,
            IRespuestaHistoricalContextIndexRepository contextIndexRepository,
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalContextEventRepository eventRepository,
            IRespuestaHistoricalIndexOperationRepository operationRepository,
            IRespuestaHistoricalContextCheckpointRepository checkpointRepository,
            ILogger<RespuestaHistoricalIncrementalService> logger)
        {
            _incrementalSourceRepository = incrementalSourceRepository;
            _documentSourceRepository = documentSourceRepository;
            _contextIndexRepository = contextIndexRepository;
            _documentIndexRepository = documentIndexRepository;
            _eventRepository = eventRepository;
            _operationRepository = operationRepository;
            _checkpointRepository = checkpointRepository;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalIncrementalBatchResult>> RunIncrementalBatchAsync(
            RespuestaHistoricalIncrementalOptions options)
        {
            var validation = ValidateIncrementalOptions(options);
            if (!validation.success)
            {
                return validation;
            }

            NormalizeIncrementalOptions(options);
            var sw = Stopwatch.StartNew();
            var result = CreateResult(options.OperationId, options.Mode, options.Capability);

            try
            {
                var checkpoint = await LoadCheckpointAsync(
                    options.ProcessName,
                    options.CheckpointType,
                    options.DefaultDbAlias,
                    options.RequestId);

                ApplyCheckpoint(options, checkpoint, result);

                if (!options.DryRun)
                {
                    await InsertOperationAsync(options, checkpoint);
                }

                var batch = options.SourceHasReliableUpdatedAt && options.Mode == RespuestaHistoricalIncrementalModes.ByUpdatedAt
                    ? await _incrementalSourceRepository.GetUpdatedAtBatchAsync(options)
                    : await _incrementalSourceRepository.GetNewByIdBatchAsync(options);

                if (!batch.success)
                {
                    return Failure(result, "CTX_HIST_INCREMENTAL_SOURCE_QUERY_FAILED", options.RequestId, batch.message, batch.errors);
                }

                await ProcessRowsAsync(batch.data ?? [], options, result, isReconciliation: false);

                if (!options.DryRun && result.NewCheckpointId.HasValue)
                {
                    await InsertCheckpointAsync(
                        options.ProcessName,
                        options.CheckpointType,
                        result.NewCheckpointId,
                        result.NewCheckpointUpdatedAt,
                        options.OperationId,
                        options.RequestId,
                        options.DefaultDbAlias);
                }

                CompleteResult(sw, result);
                LogCompleted(options.RequestId, result);
                return Success(result, "OK", options.RequestId);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = "failed";
                return Failure(result, "CTX_HIST_INCREMENTAL_UNEXPECTED", options.RequestId, Sanitize(ex.Message), null);
            }
        }

        public async Task<AppResponses<RespuestaHistoricalIncrementalBatchResult>> RunReconciliationBatchAsync(
            RespuestaHistoricalReconciliationOptions options)
        {
            var validation = ValidateReconciliationOptions(options);
            if (!validation.success)
            {
                return validation;
            }

            NormalizeReconciliationOptions(options);
            var sw = Stopwatch.StartNew();
            var result = CreateResult(options.OperationId, options.Mode, options.Capability);

            try
            {
                var checkpoint = await LoadCheckpointAsync(
                    options.ProcessName,
                    options.CheckpointType,
                    options.DefaultDbAlias,
                    options.RequestId);

                result.PreviousCheckpointId = checkpoint?.last_id_respuesta_radicado;
                result.PreviousCheckpointUpdatedAt = checkpoint?.last_source_updated_at;

                if (!options.DryRun)
                {
                    await InsertOperationAsync(options, checkpoint);
                }

                var batch = await _incrementalSourceRepository.GetReconciliationWindowAsync(options);
                if (!batch.success)
                {
                    return Failure(result, "CTX_HIST_RECONCILIATION_SOURCE_QUERY_FAILED", options.RequestId, batch.message, batch.errors);
                }

                await ProcessRowsAsync(batch.data ?? [], options, result, isReconciliation: true);

                if (!options.DryRun && result.NewCheckpointId.HasValue)
                {
                    await InsertCheckpointAsync(
                        options.ProcessName,
                        options.CheckpointType,
                        result.NewCheckpointId,
                        result.NewCheckpointUpdatedAt,
                        options.OperationId,
                        options.RequestId,
                        options.DefaultDbAlias);
                }

                CompleteResult(sw, result);
                LogCompleted(options.RequestId, result);
                return Success(result, "OK", options.RequestId);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = "failed";
                return Failure(result, "CTX_HIST_RECONCILIATION_UNEXPECTED", options.RequestId, Sanitize(ex.Message), null);
            }
        }

        private async Task ProcessRowsAsync(
            IEnumerable<RespuestaHistoricalIncrementalSourceRow> rows,
            RespuestaHistoricalIncrementalOptions options,
            RespuestaHistoricalIncrementalBatchResult result,
            bool isReconciliation)
        {
            foreach (var row in ApplyMaxRegistros(rows, options.MaxRegistros))
            {
                await ProcessRowAsync(row, options.DefaultDbAlias, options.RequestId, options.OperationId, options.DryRun, options.Force, result, isReconciliation);
            }
        }

        private async Task ProcessRowsAsync(
            IEnumerable<RespuestaHistoricalIncrementalSourceRow> rows,
            RespuestaHistoricalReconciliationOptions options,
            RespuestaHistoricalIncrementalBatchResult result,
            bool isReconciliation)
        {
            foreach (var row in ApplyMaxRegistros(rows, options.MaxRegistros))
            {
                await ProcessRowAsync(row, options.DefaultDbAlias, options.RequestId, options.OperationId, options.DryRun, options.Force, result, isReconciliation);
            }
        }

        private async Task ProcessRowAsync(
            RespuestaHistoricalIncrementalSourceRow row,
            string defaultDbAlias,
            string requestId,
            string operationId,
            bool dryRun,
            bool force,
            RespuestaHistoricalIncrementalBatchResult result,
            bool isReconciliation)
        {
            result.DetectedCount++;
            result.NewCheckpointId = row.IdRespuestaRadicado;
            result.NewCheckpointUpdatedAt = row.ReliableUpdatedAt ?? row.SourceUpdatedAt;

            if (!row.FechaRespuesta.HasValue)
            {
                result.SkippedSameHashCount++;
                return;
            }

            try
            {
                var documents = await _documentSourceRepository.ResolveDocumentsAsync(ToBackfillRow(row), defaultDbAlias, requestId);
                if (!documents.success)
                {
                    result.FailedCount++;
                    await InsertEventAsync(operationId, row, "document_resolution", "failed", "CTX_HIST_INCREMENTAL_DOCUMENT_RESOLUTION_FAILED", documents.message, defaultDbAlias, requestId, dryRun);
                    return;
                }

                var candidates = documents.data ?? [];
                result.MainDocumentCount += candidates.Count(x => x.SourceType == "principal");
                result.AttachmentCount += candidates.Count(x => x.SourceType == "anexo");

                var rowChanged = force || await HasAnyChangedDocumentAsync(candidates, defaultDbAlias, requestId);
                if (!rowChanged)
                {
                    result.SkippedSameHashCount++;
                    await InsertEventAsync(operationId, row, "incremental_skip", "skipped", null, "Hash/fuente sin cambios", defaultDbAlias, requestId, dryRun);
                    return;
                }

                if (!dryRun)
                {
                    await _contextIndexRepository.InsertAsync(MapContextRecord(row), defaultDbAlias, requestId);
                    foreach (var candidate in candidates)
                    {
                        var existing = await _documentIndexRepository.GetByStableSourceIdAsync(candidate.StableSourceId, defaultDbAlias, requestId);
                        if (!force && existing.success && (existing.data?.Any(x => x.content_hash == candidate.ContentHash) ?? false))
                        {
                            continue;
                        }

                        await _documentIndexRepository.InsertAsync(MapDocumentRecord(candidate), defaultDbAlias, requestId);
                    }

                    await InsertEventAsync(operationId, row, isReconciliation ? "reconciliation_row" : "incremental_row", "processed", null, null, defaultDbAlias, requestId, dryRun);
                }

                result.UpdatedCount++;
                if (isReconciliation)
                {
                    result.ReconciledCount++;
                }
            }
            catch (Exception ex)
            {
                result.FailedCount++;
                await InsertEventAsync(operationId, row, isReconciliation ? "reconciliation_row" : "incremental_row", "failed", "CTX_HIST_INCREMENTAL_ROW_FAILED", Sanitize(ex.Message), defaultDbAlias, requestId, dryRun);
            }
        }

        private async Task<bool> HasAnyChangedDocumentAsync(
            IReadOnlyCollection<RespuestaHistoricalBackfillDocumentCandidate> candidates,
            string defaultDbAlias,
            string requestId)
        {
            if (candidates.Count == 0)
            {
                return true;
            }

            foreach (var candidate in candidates)
            {
                var existing = await _documentIndexRepository.GetByStableSourceIdAsync(candidate.StableSourceId, defaultDbAlias, requestId);
                if (!existing.success || existing.data == null || existing.data.Count == 0)
                {
                    return true;
                }

                if (!existing.data.Any(x => x.content_hash == candidate.ContentHash))
                {
                    return true;
                }
            }

            return false;
        }

        private async Task<RespuestaHistoricalContextCheckpointRecord?> LoadCheckpointAsync(
            string processName,
            string checkpointType,
            string defaultDbAlias,
            string requestId)
        {
            var checkpoint = await _checkpointRepository.GetByProcessAsync(processName, checkpointType, defaultDbAlias, requestId);
            return checkpoint.success
                ? checkpoint.data?.OrderByDescending(x => x.updated_at ?? x.created_at).FirstOrDefault()
                : null;
        }

        private static void ApplyCheckpoint(
            RespuestaHistoricalIncrementalOptions options,
            RespuestaHistoricalContextCheckpointRecord? checkpoint,
            RespuestaHistoricalIncrementalBatchResult result)
        {
            result.PreviousCheckpointId = checkpoint?.last_id_respuesta_radicado;
            result.PreviousCheckpointUpdatedAt = checkpoint?.last_source_updated_at;

            if (!options.DesdeIdRespuestaRadicado.HasValue && checkpoint?.last_id_respuesta_radicado > 0)
            {
                options.DesdeIdRespuestaRadicado = checkpoint.last_id_respuesta_radicado;
            }

            if (options.SourceHasReliableUpdatedAt
                && !options.DesdeFechaActualizacion.HasValue
                && checkpoint?.last_source_updated_at != null)
            {
                options.DesdeFechaActualizacion = checkpoint.last_source_updated_at;
            }
        }

        private Task InsertOperationAsync(
            RespuestaHistoricalIncrementalOptions options,
            RespuestaHistoricalContextCheckpointRecord? checkpoint)
        {
            return _operationRepository.InsertAsync(new RespuestaHistoricalIndexOperationRecord
            {
                operation_id = options.OperationId,
                operation_type = "incremental",
                operation_status = "running",
                request_id = options.RequestId,
                default_db_alias = options.DefaultDbAlias,
                reason = options.Reason,
                dry_run = options.DryRun,
                force = options.Force,
                tramite_documento = options.TramiteDocumento,
                desde_id_respuesta_radicado = options.DesdeIdRespuestaRadicado,
                hasta_id_respuesta_radicado = options.HastaIdRespuestaRadicado,
                desde_fecha = options.DesdeFechaActualizacion,
                hasta_fecha = options.HastaFechaActualizacion,
                batch_size = options.BatchSize,
                max_registros = options.MaxRegistros,
                previous_checkpoint_json = checkpoint == null ? null : $"{{\"last_id_respuesta_radicado\":{checkpoint.last_id_respuesta_radicado},\"last_source_updated_at\":\"{checkpoint.last_source_updated_at:O}\"}}",
                payload_json = $"{{\"mode\":\"{options.Mode}\",\"capability\":\"{options.Capability}\"}}",
                started_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private Task InsertOperationAsync(
            RespuestaHistoricalReconciliationOptions options,
            RespuestaHistoricalContextCheckpointRecord? checkpoint)
        {
            return _operationRepository.InsertAsync(new RespuestaHistoricalIndexOperationRecord
            {
                operation_id = options.OperationId,
                operation_type = "reconciliation",
                operation_status = "running",
                request_id = options.RequestId,
                default_db_alias = options.DefaultDbAlias,
                reason = options.Reason,
                dry_run = options.DryRun,
                force = options.Force,
                desde_id_respuesta_radicado = options.DesdeIdRespuestaRadicado,
                hasta_id_respuesta_radicado = options.HastaIdRespuestaRadicado,
                desde_fecha = options.DesdeFechaRespuesta,
                hasta_fecha = options.HastaFechaRespuesta,
                batch_size = options.BatchSize,
                max_registros = options.MaxRegistros,
                previous_checkpoint_json = checkpoint == null ? null : $"{{\"last_id_respuesta_radicado\":{checkpoint.last_id_respuesta_radicado}}}",
                payload_json = $"{{\"mode\":\"{options.Mode}\",\"capability\":\"{options.Capability}\"}}",
                started_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private Task InsertCheckpointAsync(
            string processName,
            string checkpointType,
            long? lastIdRespuestaRadicado,
            DateTime? lastSourceUpdatedAt,
            string operationId,
            string requestId,
            string defaultDbAlias)
        {
            return _checkpointRepository.InsertAsync(new RespuestaHistoricalContextCheckpointRecord
            {
                process_name = processName,
                checkpoint_type = checkpointType,
                last_id_respuesta_radicado = lastIdRespuestaRadicado,
                last_source_updated_at = lastSourceUpdatedAt,
                status = "active",
                metadata_json = $"{{\"operation_id\":\"{operationId}\",\"request_id\":\"{requestId}\"}}",
                created_at = DateTime.UtcNow,
                updated_at = DateTime.UtcNow
            }, defaultDbAlias, requestId);
        }

        private Task InsertEventAsync(
            string operationId,
            RespuestaHistoricalIncrementalSourceRow row,
            string eventType,
            string eventStatus,
            string? errorCode,
            string? errorMessage,
            string defaultDbAlias,
            string requestId,
            bool dryRun)
        {
            if (dryRun)
            {
                return Task.CompletedTask;
            }

            return _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
            {
                operation_id = operationId,
                event_type = eventType,
                event_status = eventStatus,
                tramite_documento = row.TramiteDocumento,
                radicado = row.Radicado,
                id_tarea_wf = row.IdTareaWf,
                id_respuesta_radicado = row.IdRespuestaRadicado,
                error_code = errorCode,
                error_message = errorMessage,
                payload_json = $"{{\"mode\":\"{row.DetectionMode}\",\"capability\":\"{row.Capability}\"}}",
                created_at = DateTime.UtcNow,
                processed_at = DateTime.UtcNow
            }, defaultDbAlias, requestId);
        }

        private static RespuestaHistoricalBackfillSourceRow ToBackfillRow(RespuestaHistoricalIncrementalSourceRow row)
        {
            return new RespuestaHistoricalBackfillSourceRow
            {
                IdRespuestaRadicado = row.IdRespuestaRadicado,
                TramiteDocumento = row.TramiteDocumento,
                Radicado = row.Radicado,
                IdTareaWf = row.IdTareaWf,
                RadicadoRespuesta = row.RadicadoRespuesta,
                FechaRegistro = row.FechaRegistro,
                FechaVence = row.FechaVence,
                FechaRespuesta = row.FechaRespuesta,
                EstadoRespuesta = row.EstadoRespuesta,
                EstadoAprobacion = row.EstadoAprobacion,
                TipoRespuesta = row.TipoRespuesta,
                TipoRadicado = row.TipoRadicado,
                Asunto = row.Asunto,
                Destinatario = row.Destinatario,
                AreaResponsable = row.AreaResponsable,
                UsuarioResponsable = row.UsuarioResponsable,
                IdImagenRespuesta = row.IdImagenRespuesta,
                SourceUpdatedAt = row.ReliableUpdatedAt ?? row.SourceUpdatedAt
            };
        }

        private static RespuestaHistoricalContextIndexRecord MapContextRecord(RespuestaHistoricalIncrementalSourceRow row)
        {
            return new RespuestaHistoricalContextIndexRecord
            {
                tramite_documento = row.TramiteDocumento,
                radicado = row.Radicado,
                id_tarea_wf = row.IdTareaWf,
                id_respuesta_radicado = row.IdRespuestaRadicado,
                radicado_respuesta = row.RadicadoRespuesta,
                fecha_registro = row.FechaRegistro,
                fecha_vence = row.FechaVence,
                fecha_respuesta = row.FechaRespuesta,
                estado_respuesta = row.EstadoRespuesta,
                estado_aprobacion = row.EstadoAprobacion,
                tipo_respuesta = row.TipoRespuesta,
                tipo_radicado = row.TipoRadicado,
                asunto = row.Asunto,
                destinatario = row.Destinatario,
                area_responsable = row.AreaResponsable,
                usuario_responsable = row.UsuarioResponsable,
                context_status = "indexed",
                source_hash = $"{row.IdRespuestaRadicado}:{row.ReliableUpdatedAt ?? row.SourceUpdatedAt:O}",
                source_updated_at = row.ReliableUpdatedAt ?? row.SourceUpdatedAt,
                indexed_at = DateTime.UtcNow,
                updated_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            };
        }

        private static RespuestaHistoricalDocumentIndexRecord MapDocumentRecord(RespuestaHistoricalBackfillDocumentCandidate candidate)
        {
            return new RespuestaHistoricalDocumentIndexRecord
            {
                stable_source_id = candidate.StableSourceId,
                source_type = candidate.SourceType,
                id_respuesta_radicado = candidate.IdRespuestaRadicado,
                id_anexo_respuesta = candidate.IdAnexoRespuesta,
                id_documento = candidate.IdDocumento,
                gabinete = candidate.Gabinete,
                nombre_archivo = candidate.NombreArchivo,
                tipo_documento = candidate.TipoDocumento,
                extension = candidate.Extension,
                content_hash = candidate.ContentHash,
                extraction_status = "pending",
                indexed_at = DateTime.UtcNow,
                updated_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            };
        }

        private static IEnumerable<RespuestaHistoricalIncrementalSourceRow> ApplyMaxRegistros(
            IEnumerable<RespuestaHistoricalIncrementalSourceRow> rows,
            int? maxRegistros)
        {
            return maxRegistros.GetValueOrDefault() > 0 ? rows.Take(maxRegistros.Value) : rows;
        }

        private static void NormalizeIncrementalOptions(RespuestaHistoricalIncrementalOptions options)
        {
            options.OperationId = NormalizeOperationId(options.OperationId, "incremental");
            options.RequestId = NormalizeRequestId(options.RequestId);
            options.DefaultDbAlias = options.DefaultDbAlias.Trim();
            options.BatchSize = Math.Clamp(options.BatchSize, 1, 1000);

            if (options.SourceHasReliableUpdatedAt && !string.IsNullOrWhiteSpace(options.UpdatedAtColumnName))
            {
                options.Mode = RespuestaHistoricalIncrementalModes.ByUpdatedAt;
                options.Capability = RespuestaHistoricalIncrementalCapabilities.UpdatedAtIncremental;
                options.CheckpointType = "updated_at";
            }
            else
            {
                options.Mode = RespuestaHistoricalIncrementalModes.ByIdPlusReconciliation;
                options.Capability = RespuestaHistoricalIncrementalCapabilities.InsertOnly;
                options.CheckpointType = "id_respuesta_radicado";
            }
        }

        private static void NormalizeReconciliationOptions(RespuestaHistoricalReconciliationOptions options)
        {
            options.OperationId = NormalizeOperationId(options.OperationId, "reconciliation");
            options.RequestId = NormalizeRequestId(options.RequestId);
            options.DefaultDbAlias = options.DefaultDbAlias.Trim();
            options.BatchSize = Math.Clamp(options.BatchSize, 1, 1000);
            options.Mode = RespuestaHistoricalIncrementalModes.Reconciliation;
            options.Capability = RespuestaHistoricalIncrementalCapabilities.Reconciliation;
        }

        private static string NormalizeOperationId(string operationId, string prefix)
        {
            return string.IsNullOrWhiteSpace(operationId)
                ? $"{prefix}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..45]
                : operationId.Trim();
        }

        private static string NormalizeRequestId(string requestId)
        {
            return string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        }

        private static AppResponses<RespuestaHistoricalIncrementalBatchResult> ValidateIncrementalOptions(
            RespuestaHistoricalIncrementalOptions? options)
        {
            if (options == null)
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_INCREMENTAL_OPTIONS_REQUIRED", string.Empty, "Opciones requeridas", null);
            }

            if (string.IsNullOrWhiteSpace(options.DefaultDbAlias))
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_INCREMENTAL_ALIAS_REQUIRED", options.RequestId, "DefaultDbAlias requerido", null);
            }

            if (options.Force && string.IsNullOrWhiteSpace(options.Reason))
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_INCREMENTAL_REASON_REQUIRED", options.RequestId, "Reason requerido cuando force=true", null);
            }

            if (options.BatchSize <= 0 || options.BatchSize > 1000)
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_INCREMENTAL_BATCH_INVALID", options.RequestId, "BatchSize debe estar entre 1 y 1000", null);
            }

            return Success(new RespuestaHistoricalIncrementalBatchResult(), "OK", options.RequestId);
        }

        private static AppResponses<RespuestaHistoricalIncrementalBatchResult> ValidateReconciliationOptions(
            RespuestaHistoricalReconciliationOptions? options)
        {
            if (options == null)
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_RECONCILIATION_OPTIONS_REQUIRED", string.Empty, "Opciones requeridas", null);
            }

            if (string.IsNullOrWhiteSpace(options.DefaultDbAlias))
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_RECONCILIATION_ALIAS_REQUIRED", options.RequestId, "DefaultDbAlias requerido", null);
            }

            if (options.Force && string.IsNullOrWhiteSpace(options.Reason))
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_RECONCILIATION_REASON_REQUIRED", options.RequestId, "Reason requerido cuando force=true", null);
            }

            if (options.BatchSize <= 0 || options.BatchSize > 1000)
            {
                return Failure(new RespuestaHistoricalIncrementalBatchResult(), "CTX_HIST_RECONCILIATION_BATCH_INVALID", options.RequestId, "BatchSize debe estar entre 1 y 1000", null);
            }

            return Success(new RespuestaHistoricalIncrementalBatchResult(), "OK", options.RequestId);
        }

        private static RespuestaHistoricalIncrementalBatchResult CreateResult(string operationId, string mode, string capability)
        {
            return new RespuestaHistoricalIncrementalBatchResult
            {
                OperationId = operationId,
                BatchId = $"{operationId}:{DateTime.UtcNow:yyyyMMddHHmmssfff}",
                Mode = mode,
                Capability = capability,
                MetaStatus = "running"
            };
        }

        private static void CompleteResult(Stopwatch sw, RespuestaHistoricalIncrementalBatchResult result)
        {
            sw.Stop();
            result.DurationMs = sw.ElapsedMilliseconds;
            result.MetaStatus = result.FailedCount > 0 ? "partial" : result.DetectedCount == 0 ? "empty" : "success";
        }

        private void LogCompleted(string requestId, RespuestaHistoricalIncrementalBatchResult result)
        {
            _logger.LogInformation(
                "RespuestaHistoricalIncremental batch completed batchId={BatchId} operationId={OperationId} requestId={RequestId} mode={Mode} capability={Capability} previousCheckpoint={PreviousCheckpoint} newCheckpoint={NewCheckpoint} detected={Detected} updated={Updated} skippedSameHash={SkippedSameHash} failed={Failed} durationMs={DurationMs} metaStatus={MetaStatus}",
                result.BatchId,
                result.OperationId,
                requestId,
                result.Mode,
                result.Capability,
                result.PreviousCheckpointId,
                result.NewCheckpointId,
                result.DetectedCount,
                result.UpdatedCount,
                result.SkippedSameHashCount,
                result.FailedCount,
                result.DurationMs,
                result.MetaStatus);
        }

        private static AppResponses<RespuestaHistoricalIncrementalBatchResult> Success(
            RespuestaHistoricalIncrementalBatchResult data,
            string message,
            string requestId)
        {
            return new AppResponses<RespuestaHistoricalIncrementalBatchResult>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = data.MetaStatus, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalIncrementalBatchResult> Failure(
            RespuestaHistoricalIncrementalBatchResult data,
            string code,
            string requestId,
            string? detail,
            object[]? upstreamErrors)
        {
            var message = Sanitize(detail);
            data.MetaStatus = "failed";
            return new AppResponses<RespuestaHistoricalIncrementalBatchResult>
            {
                success = false,
                message = $"{message}. Code={code}. RequestId={requestId}",
                data = data,
                meta = new AppMeta { Status = "failed", RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = "Incremental",
                        Code = code,
                        Field = "contextoHistoricoIncremental",
                        Message = message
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
