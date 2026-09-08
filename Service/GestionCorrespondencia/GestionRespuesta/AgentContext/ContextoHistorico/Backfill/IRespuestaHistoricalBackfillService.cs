using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Backfill
{
    public interface IRespuestaHistoricalBackfillService
    {
        Task<AppResponses<RespuestaHistoricalBackfillBatchResult>> RunBatchAsync(
            RespuestaHistoricalBackfillOptions options);
    }

    public sealed class RespuestaHistoricalBackfillService : IRespuestaHistoricalBackfillService
    {
        private readonly IRespuestaHistoricalBackfillSourceRepository _sourceRepository;
        private readonly IRespuestaHistoricalContextIndexRepository _contextIndexRepository;
        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalContextEventRepository _eventRepository;
        private readonly IRespuestaHistoricalIndexOperationRepository _operationRepository;
        private readonly IRespuestaHistoricalContextCheckpointRepository _checkpointRepository;
        private readonly ILogger<RespuestaHistoricalBackfillService> _logger;

        public RespuestaHistoricalBackfillService(
            IRespuestaHistoricalBackfillSourceRepository sourceRepository,
            IRespuestaHistoricalContextIndexRepository contextIndexRepository,
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalContextEventRepository eventRepository,
            IRespuestaHistoricalIndexOperationRepository operationRepository,
            IRespuestaHistoricalContextCheckpointRepository checkpointRepository,
            ILogger<RespuestaHistoricalBackfillService> logger)
        {
            _sourceRepository = sourceRepository;
            _contextIndexRepository = contextIndexRepository;
            _documentIndexRepository = documentIndexRepository;
            _eventRepository = eventRepository;
            _operationRepository = operationRepository;
            _checkpointRepository = checkpointRepository;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalBackfillBatchResult>> RunBatchAsync(
            RespuestaHistoricalBackfillOptions options)
        {
            var validation = ValidateOptions(options);
            if (!validation.success)
            {
                return validation;
            }

            NormalizeOptions(options);
            var sw = Stopwatch.StartNew();
            var batchId = $"{options.OperationId}:{DateTime.UtcNow:yyyyMMddHHmmssfff}";
            var result = new RespuestaHistoricalBackfillBatchResult
            {
                OperationId = options.OperationId,
                BatchId = batchId,
                FromId = options.DesdeIdRespuestaRadicado,
                ToId = options.HastaIdRespuestaRadicado,
                MetaStatus = "running"
            };

            try
            {
                var checkpoint = await LoadCheckpointAsync(options);
                if (!options.DesdeIdRespuestaRadicado.HasValue && checkpoint?.last_id_respuesta_radicado > 0)
                {
                    options.DesdeIdRespuestaRadicado = checkpoint.last_id_respuesta_radicado;
                    result.FromId = checkpoint.last_id_respuesta_radicado;
                }

                if (!options.DryRun)
                {
                    await InsertOperationAsync(options, checkpoint);
                }

                var batch = await _sourceRepository.GetEffectiveBatchAsync(options);
                if (!batch.success)
                {
                    return Failure(result, "CTX_HIST_BACKFILL_SOURCE_QUERY_FAILED", options.RequestId, batch.message, batch.errors);
                }

                var rows = batch.data ?? [];
                result.ReadCount = rows.Count;

                foreach (var row in ApplyMaxRegistros(rows, options.MaxRegistros))
                {
                    result.LastIdRespuestaRadicado = row.IdRespuestaRadicado;

                    if (!row.FechaRespuesta.HasValue)
                    {
                        result.SkippedCount++;
                        continue;
                    }

                    var processResult = await ProcessRowAsync(row, options);
                    result.IndexedCount += processResult.Indexed ? 1 : 0;
                    result.FailedCount += processResult.Failed ? 1 : 0;
                    result.SkippedCount += processResult.Skipped ? 1 : 0;
                    result.MainDocumentCount += processResult.MainDocumentCount;
                    result.AttachmentCount += processResult.AttachmentCount;
                }

                if (!options.DryRun && result.LastIdRespuestaRadicado.HasValue)
                {
                    await InsertCheckpointAsync(options, result.LastIdRespuestaRadicado.Value);
                }

                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = result.FailedCount > 0 ? "partial" : result.ReadCount == 0 ? "empty" : "success";

                _logger.LogInformation(
                    "RespuestaHistoricalBackfill batch completed batchId={BatchId} operationId={OperationId} requestId={RequestId} fromId={FromId} toId={ToId} read={Read} indexed={Indexed} failed={Failed} mainDocuments={MainDocuments} attachments={Attachments} durationMs={DurationMs} metaStatus={MetaStatus}",
                    result.BatchId,
                    result.OperationId,
                    options.RequestId,
                    result.FromId,
                    result.ToId,
                    result.ReadCount,
                    result.IndexedCount,
                    result.FailedCount,
                    result.MainDocumentCount,
                    result.AttachmentCount,
                    result.DurationMs,
                    result.MetaStatus);

                return Success(result, "OK", options.RequestId);
            }
            catch (Exception ex)
            {
                sw.Stop();
                result.DurationMs = sw.ElapsedMilliseconds;
                result.MetaStatus = "failed";
                return Failure(result, "CTX_HIST_BACKFILL_UNEXPECTED", options.RequestId, Sanitize(ex.Message), null);
            }
        }

        private async Task<RowProcessResult> ProcessRowAsync(
            RespuestaHistoricalBackfillSourceRow row,
            RespuestaHistoricalBackfillOptions options)
        {
            try
            {
                var documents = await _sourceRepository.ResolveDocumentsAsync(row, options.DefaultDbAlias, options.RequestId);
                if (!documents.success)
                {
                    await InsertEventAsync(options, row, "document_resolution", "failed", "CTX_HIST_DOCUMENT_RESOLUTION_FAILED", documents.message);
                    return RowProcessResult.FailedResult();
                }

                var candidates = documents.data ?? [];
                if (!options.DryRun)
                {
                    await _contextIndexRepository.InsertAsync(MapContextRecord(row), options.DefaultDbAlias, options.RequestId);

                    foreach (var candidate in candidates)
                    {
                        var existing = await _documentIndexRepository.GetByStableSourceIdAsync(candidate.StableSourceId, options.DefaultDbAlias, options.RequestId);
                        if (!options.Force && existing.success && (existing.data?.Count ?? 0) > 0)
                        {
                            await InsertEventAsync(options, row, "document_skip", "skipped", null, "Documento ya indexado por stable_source_id");
                            continue;
                        }

                        await _documentIndexRepository.InsertAsync(MapDocumentRecord(candidate), options.DefaultDbAlias, options.RequestId);
                    }

                    await InsertEventAsync(options, row, "backfill_row", "processed", null, null);
                }

                return new RowProcessResult(
                    Indexed: true,
                    Failed: false,
                    Skipped: false,
                    MainDocumentCount: candidates.Count(x => x.SourceType == "principal"),
                    AttachmentCount: candidates.Count(x => x.SourceType == "anexo"));
            }
            catch (Exception ex)
            {
                await InsertEventAsync(options, row, "backfill_row", "failed", "CTX_HIST_ROW_FAILED", Sanitize(ex.Message));
                return RowProcessResult.FailedResult();
            }
        }

        private async Task<RespuestaHistoricalContextCheckpointRecord?> LoadCheckpointAsync(RespuestaHistoricalBackfillOptions options)
        {
            var checkpoint = await _checkpointRepository.GetByProcessAsync(
                options.ProcessName,
                options.CheckpointType,
                options.DefaultDbAlias,
                options.RequestId);

            return checkpoint.success
                ? checkpoint.data?.OrderByDescending(x => x.updated_at ?? x.created_at).FirstOrDefault()
                : null;
        }

        private Task InsertOperationAsync(
            RespuestaHistoricalBackfillOptions options,
            RespuestaHistoricalContextCheckpointRecord? checkpoint)
        {
            return _operationRepository.InsertAsync(new RespuestaHistoricalIndexOperationRecord
            {
                operation_id = options.OperationId,
                operation_type = "backfill",
                operation_status = "running",
                request_id = options.RequestId,
                default_db_alias = options.DefaultDbAlias,
                reason = options.Reason,
                dry_run = options.DryRun,
                force = options.Force,
                tramite_documento = options.TramiteDocumento,
                desde_id_respuesta_radicado = options.DesdeIdRespuestaRadicado,
                hasta_id_respuesta_radicado = options.HastaIdRespuestaRadicado,
                batch_size = options.BatchSize,
                max_registros = options.MaxRegistros,
                previous_checkpoint_json = checkpoint == null ? null : $"{{\"last_id_respuesta_radicado\":{checkpoint.last_id_respuesta_radicado}}}",
                started_at = DateTime.UtcNow,
                created_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private Task InsertCheckpointAsync(RespuestaHistoricalBackfillOptions options, long lastIdRespuestaRadicado)
        {
            return _checkpointRepository.InsertAsync(new RespuestaHistoricalContextCheckpointRecord
            {
                process_name = options.ProcessName,
                checkpoint_type = options.CheckpointType,
                last_id_respuesta_radicado = lastIdRespuestaRadicado,
                status = "active",
                metadata_json = $"{{\"operation_id\":\"{options.OperationId}\",\"request_id\":\"{options.RequestId}\"}}",
                created_at = DateTime.UtcNow,
                updated_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private Task InsertEventAsync(
            RespuestaHistoricalBackfillOptions options,
            RespuestaHistoricalBackfillSourceRow row,
            string eventType,
            string eventStatus,
            string? errorCode,
            string? errorMessage)
        {
            if (options.DryRun)
            {
                return Task.CompletedTask;
            }

            return _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
            {
                operation_id = options.OperationId,
                event_type = eventType,
                event_status = eventStatus,
                tramite_documento = row.TramiteDocumento,
                radicado = row.Radicado,
                id_tarea_wf = row.IdTareaWf,
                id_respuesta_radicado = row.IdRespuestaRadicado,
                error_code = errorCode,
                error_message = errorMessage,
                created_at = DateTime.UtcNow,
                processed_at = DateTime.UtcNow
            }, options.DefaultDbAlias, options.RequestId);
        }

        private static RespuestaHistoricalContextIndexRecord MapContextRecord(RespuestaHistoricalBackfillSourceRow row)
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
                source_hash = $"{row.IdRespuestaRadicado}:{row.SourceUpdatedAt:O}",
                source_updated_at = row.SourceUpdatedAt,
                indexed_at = DateTime.UtcNow,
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
                created_at = DateTime.UtcNow
            };
        }

        private static IEnumerable<RespuestaHistoricalBackfillSourceRow> ApplyMaxRegistros(
            IEnumerable<RespuestaHistoricalBackfillSourceRow> rows,
            int? maxRegistros)
        {
            return maxRegistros.GetValueOrDefault() > 0 ? rows.Take(maxRegistros.Value) : rows;
        }

        private static void NormalizeOptions(RespuestaHistoricalBackfillOptions options)
        {
            options.OperationId = string.IsNullOrWhiteSpace(options.OperationId)
                ? $"backfill-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..45]
                : options.OperationId.Trim();
            options.RequestId = string.IsNullOrWhiteSpace(options.RequestId)
                ? Guid.NewGuid().ToString("N")
                : options.RequestId.Trim();
            options.DefaultDbAlias = options.DefaultDbAlias.Trim();
            options.BatchSize = Math.Clamp(options.BatchSize, 1, 1000);
        }

        private static AppResponses<RespuestaHistoricalBackfillBatchResult> ValidateOptions(
            RespuestaHistoricalBackfillOptions? options)
        {
            if (options == null)
            {
                return Failure(new RespuestaHistoricalBackfillBatchResult(), "CTX_HIST_BACKFILL_OPTIONS_REQUIRED", string.Empty, "Opciones requeridas", null);
            }

            if (string.IsNullOrWhiteSpace(options.DefaultDbAlias))
            {
                return Failure(new RespuestaHistoricalBackfillBatchResult(), "CTX_HIST_BACKFILL_ALIAS_REQUIRED", options.RequestId, "DefaultDbAlias requerido", null);
            }

            if (options.Force && string.IsNullOrWhiteSpace(options.Reason))
            {
                return Failure(new RespuestaHistoricalBackfillBatchResult(), "CTX_HIST_BACKFILL_REASON_REQUIRED", options.RequestId, "Reason requerido cuando force=true", null);
            }

            if (options.BatchSize <= 0 || options.BatchSize > 1000)
            {
                return Failure(new RespuestaHistoricalBackfillBatchResult(), "CTX_HIST_BACKFILL_BATCH_INVALID", options.RequestId, "BatchSize debe estar entre 1 y 1000", null);
            }

            return Success(new RespuestaHistoricalBackfillBatchResult(), "OK", options.RequestId);
        }

        private static AppResponses<RespuestaHistoricalBackfillBatchResult> Success(
            RespuestaHistoricalBackfillBatchResult data,
            string message,
            string requestId)
        {
            return new AppResponses<RespuestaHistoricalBackfillBatchResult>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = data.MetaStatus, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalBackfillBatchResult> Failure(
            RespuestaHistoricalBackfillBatchResult data,
            string code,
            string requestId,
            string? detail,
            object[]? upstreamErrors)
        {
            var message = Sanitize(detail);
            data.MetaStatus = "failed";
            return new AppResponses<RespuestaHistoricalBackfillBatchResult>
            {
                success = false,
                message = $"{message}. Code={code}. RequestId={requestId}",
                data = data,
                meta = new AppMeta { Status = "failed", RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = "Backfill",
                        Code = code,
                        Field = "contextoHistoricoBackfill",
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

        private sealed record RowProcessResult(
            bool Indexed,
            bool Failed,
            bool Skipped,
            int MainDocumentCount,
            int AttachmentCount)
        {
            public static RowProcessResult FailedResult() => new(false, true, false, 0, 0);
        }
    }
}
