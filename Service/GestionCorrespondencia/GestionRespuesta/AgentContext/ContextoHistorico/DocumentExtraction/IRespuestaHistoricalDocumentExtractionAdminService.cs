using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction
{
    public interface IRespuestaHistoricalDocumentExtractionAdminService
    {
        Task<AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto>> RunAsync(
            RespuestaHistoricalDocumentExtractionRunRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context);
    }

    public sealed class RespuestaHistoricalDocumentExtractionAdminService : IRespuestaHistoricalDocumentExtractionAdminService
    {
        private const int MaxSynchronousDocuments = 20;
        private const int MaxRangeWidth = 1000;

        private static readonly HashSet<string> AllowedStatuses = new(StringComparer.OrdinalIgnoreCase)
        {
            RespuestaHistoricalDocumentExtractionStatuses.Pending,
            RespuestaHistoricalDocumentExtractionStatuses.Failed,
            RespuestaHistoricalDocumentExtractionStatuses.Ready,
            RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
            RespuestaHistoricalDocumentExtractionStatuses.Unsupported,
            RespuestaHistoricalDocumentExtractionStatuses.Skipped,
            RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate
        };

        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalDocumentExtractionService _extractionService;
        private readonly ILogger<RespuestaHistoricalDocumentExtractionAdminService> _logger;

        public RespuestaHistoricalDocumentExtractionAdminService(
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalDocumentExtractionService extractionService,
            ILogger<RespuestaHistoricalDocumentExtractionAdminService> logger)
        {
            _documentIndexRepository = documentIndexRepository;
            _extractionService = extractionService;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto>> RunAsync(
            RespuestaHistoricalDocumentExtractionRunRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            var validation = ValidateRequest(request, context);
            if (!validation.success)
            {
                return validation;
            }

            var sw = Stopwatch.StartNew();
            var operationId = CreateOperationId("doc-extract");
            var warnings = new List<string>();
            var statuses = NormalizeStatuses(request);
            var selected = await SelectDocumentsAsync(request, context, statuses, warnings);
            if (!selected.success)
            {
                return Failure(operationId, context.RequestId, "CTX_HIST_DOC_SELECTION_FAILED", selected.message, "selection");
            }

            var documents = selected.data ?? [];
            var response = new RespuestaHistoricalDocumentExtractionRunResponseDto
            {
                RequestId = context.RequestId,
                OperationId = operationId,
                DryRun = request.DryRun,
                Force = request.Force,
                Requested = documents.Count,
                Warnings = warnings
            };

            if (documents.Count == 0)
            {
                response.Status = "empty";
                return Success(response, "Sin documentos para extraer", context.RequestId, "empty");
            }

            var distinct = Deduplicate(documents, request, context, response);
            if (distinct.Count == 0)
            {
                response.Status = "completed";
                sw.Stop();
                response.DurationMs = sw.ElapsedMilliseconds;
                return Success(response, "OK", context.RequestId, "success");
            }

            var extraction = await _extractionService.RunBatchAsync(new RespuestaHistoricalDocumentExtractionOptions
            {
                OperationId = operationId,
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                UsuarioId = context.UsuarioId,
                Documents = distinct
                    .Select(x => new RespuestaHistoricalDocumentExtractionReference { StableSourceId = x.stable_source_id })
                    .ToList(),
                BatchSize = request.BatchSize,
                MaxFileBytes = request.MaxFileBytes,
                MaxExtractedChars = request.MaxExtractedChars,
                FragmentMaxChars = request.FragmentMaxChars,
                MaxFragments = request.MaxFragments,
                IncludeOcr = request.IncludeOcr,
                OcrProvider = request.OcrProvider,
                DryRun = request.DryRun,
                Force = request.Force,
                Reason = request.Reason
            });

            sw.Stop();
            ApplyExtractionResult(response, extraction.data, extraction.success, sw.ElapsedMilliseconds);
            response.Warnings.AddRange(extraction.data?.Warnings ?? []);

            _logger.LogInformation(
                "RespuestaHistoricalDocumentExtractionAdmin completed requestId={RequestId} operationId={OperationId} alias={Alias} selected={Selected} processed={Processed} ready={Ready} pendingOcr={PendingOcr} unsupported={Unsupported} failed={Failed} skipped={Skipped} dryRun={DryRun} force={Force} durationMs={DurationMs}",
                context.RequestId,
                operationId,
                context.DefaultDbAlias,
                documents.Count,
                response.Processed,
                response.Ready,
                response.PendingOcr,
                response.Unsupported,
                response.Failed,
                response.Skipped,
                request.DryRun,
                request.Force,
                response.DurationMs);

            if (!extraction.success)
            {
                return Failure(response, context.RequestId, "CTX_HIST_DOC_EXTRACTION_FAILED", extraction.message);
            }

            var status = response.Failed > 0 ? "partial" : "success";
            return Success(response, "OK", context.RequestId, status);
        }

        private async Task<AppResponses<List<RespuestaHistoricalDocumentIndexRecord>>> SelectDocumentsAsync(
            RespuestaHistoricalDocumentExtractionRunRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context,
            IReadOnlyCollection<string> statuses,
            List<string> warnings)
        {
            var hasStable = request.StableSourceIds.Any(x => !string.IsNullOrWhiteSpace(x));
            var hasId = request.IdRespuestaRadicado.HasValue;
            var hasRange = request.DesdeIdRespuestaRadicado.HasValue || request.HastaIdRespuestaRadicado.HasValue;

            if (hasStable)
            {
                if (hasId || hasRange)
                {
                    warnings.Add("stableSourceIds priorizado sobre idRespuestaRadicado/rango.");
                }

                var result = await _documentIndexRepository.SearchByStableSourceIdsAsync(
                    request.StableSourceIds,
                    context.DefaultDbAlias,
                    context.RequestId);

                if (!result.success)
                {
                    return result;
                }

                var rows = (result.data ?? [])
                    .Where(x => statuses.Count == 0 || statuses.Contains(x.extraction_status, StringComparer.OrdinalIgnoreCase))
                    .Take(request.MaxDocumentos)
                    .ToList();

                return Success(rows, context.RequestId, rows.Count == 0 ? "empty" : "success");
            }

            var desde = request.IdRespuestaRadicado ?? request.DesdeIdRespuestaRadicado!.Value;
            var hasta = request.IdRespuestaRadicado ?? request.HastaIdRespuestaRadicado!.Value;
            return await _documentIndexRepository.SearchByRangeAsync(
                desde,
                hasta,
                statuses,
                request.MaxDocumentos,
                context.DefaultDbAlias,
                context.RequestId);
        }

        private List<RespuestaHistoricalDocumentIndexRecord> Deduplicate(
            IReadOnlyCollection<RespuestaHistoricalDocumentIndexRecord> documents,
            RespuestaHistoricalDocumentExtractionRunRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context,
            RespuestaHistoricalDocumentExtractionRunResponseDto response)
        {
            var distinct = new List<RespuestaHistoricalDocumentIndexRecord>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var record in documents)
            {
                var key = $"{record.gabinete}:{record.id_documento}";
                if (seen.Add(key))
                {
                    distinct.Add(record);
                    continue;
                }

                response.Skipped++;
                response.Warnings.Add($"Documento duplicado omitido: {key}.");
                response.Items.Add(MapItem(record, RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate, "CTX_HIST_DOC_DUPLICATE_SOURCE"));

                if (!request.DryRun)
                {
                    _ = _documentIndexRepository.UpdateExtractionAsync(new RespuestaHistoricalDocumentIndexRecord
                    {
                        stable_source_id = record.stable_source_id,
                        extraction_status = RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate,
                        extraction_error_code = "CTX_HIST_DOC_DUPLICATE_SOURCE",
                        extraction_error_message = "Documento fisico ya cubierto por otra fuente del mismo lote",
                        fragment_count = 0,
                        last_attempt_at = DateTime.UtcNow,
                        version = record.version <= 0 ? 1 : record.version + 1
                    }, context.DefaultDbAlias, context.RequestId).GetAwaiter().GetResult();
                }
            }

            return distinct;
        }

        private static void ApplyExtractionResult(
            RespuestaHistoricalDocumentExtractionRunResponseDto response,
            RespuestaHistoricalDocumentExtractionBatchResult? result,
            bool success,
            long durationMs)
        {
            if (result == null)
            {
                response.Status = "failed";
                response.Failed++;
                response.DurationMs = durationMs;
                return;
            }

            response.Status = success ? (result.FailedCount > 0 ? "partial" : "completed") : "failed";
            response.Processed += result.ProcessedCount;
            response.Ready += result.ReadyCount;
            response.PendingOcr += result.PendingOcrCount;
            response.Unsupported += result.UnsupportedCount;
            response.Failed += result.FailedCount;
            response.Skipped += result.SkippedCount;
            response.FragmentCount += result.Items.Sum(x => x.FragmentCount);
            response.OcrProcessed += result.OcrProcessedCount;
            response.OcrReady += result.OcrReadyCount;
            response.OcrPending += result.OcrPendingCount;
            response.OcrFailed += result.OcrFailedCount;
            response.DurationMs = durationMs;
            response.Items.AddRange(result.Items.Select(MapItem));
        }

        private static RespuestaHistoricalDocumentExtractionRunItemDto MapItem(
            RespuestaHistoricalDocumentExtractionItemResult item)
        {
            return new RespuestaHistoricalDocumentExtractionRunItemDto
            {
                StableSourceId = item.StableSourceId,
                IdRespuestaRadicado = item.IdRespuestaRadicado,
                IdDocumento = item.IdDocumento,
                Gabinete = item.Gabinete,
                Extension = item.Extension,
                ExtractionStatus = item.ExtractionStatus,
                ErrorCode = item.ErrorCode,
                FragmentCount = item.FragmentCount,
                OcrAttempted = item.OcrAttempted,
                OcrProvider = item.OcrProvider,
                OcrMeanConfidence = item.OcrMeanConfidence
            };
        }

        private static RespuestaHistoricalDocumentExtractionRunItemDto MapItem(
            RespuestaHistoricalDocumentIndexRecord record,
            string status,
            string? errorCode)
        {
            return new RespuestaHistoricalDocumentExtractionRunItemDto
            {
                StableSourceId = record.stable_source_id,
                IdRespuestaRadicado = record.id_respuesta_radicado,
                IdDocumento = record.id_documento,
                Gabinete = record.gabinete,
                Extension = record.extension,
                ExtractionStatus = status,
                ErrorCode = errorCode,
                FragmentCount = 0
            };
        }

        private static List<string> NormalizeStatuses(RespuestaHistoricalDocumentExtractionRunRequestDto request)
        {
            var selected = request.Estados
                .Where(x => AllowedStatuses.Contains(x))
                .Select(x => x.Trim().ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (selected.Count > 0)
            {
                return selected;
            }

            return request.Force
                ? [RespuestaHistoricalDocumentExtractionStatuses.Pending, RespuestaHistoricalDocumentExtractionStatuses.Failed, RespuestaHistoricalDocumentExtractionStatuses.Ready]
                : [RespuestaHistoricalDocumentExtractionStatuses.Pending, RespuestaHistoricalDocumentExtractionStatuses.Failed];
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto> ValidateRequest(
            RespuestaHistoricalDocumentExtractionRunRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context)
        {
            if (string.IsNullOrWhiteSpace(context.DefaultDbAlias))
            {
                return Validation("defaulalias", "DefaultDbAlias requerido", context.RequestId);
            }

            if (context.UsuarioId <= 0)
            {
                return Validation("usuarioid", "UsuarioId requerido", context.RequestId);
            }

            if (request.Force && string.IsNullOrWhiteSpace(request.Reason))
            {
                return Validation("reason", "Reason requerido cuando force=true", context.RequestId);
            }

            if (request.MaxDocumentos <= 0 || request.MaxDocumentos > MaxSynchronousDocuments)
            {
                return Validation("maxDocumentos", $"MaxDocumentos debe estar entre 1 y {MaxSynchronousDocuments}", context.RequestId);
            }

            if (request.BatchSize <= 0 || request.BatchSize > MaxSynchronousDocuments)
            {
                return Validation("batchSize", $"BatchSize debe estar entre 1 y {MaxSynchronousDocuments}", context.RequestId);
            }

            if (request.IncludeOcr
                && !string.IsNullOrWhiteSpace(request.OcrProvider)
                && !string.Equals(request.OcrProvider, "TesseractLocal", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(request.OcrProvider, "OcrMyPdfLocal", StringComparison.OrdinalIgnoreCase))
            {
                return Validation("ocrProvider", "Proveedor OCR no soportado en esta version", context.RequestId);
            }

            var hasStable = request.StableSourceIds.Any(x => !string.IsNullOrWhiteSpace(x));
            var hasId = request.IdRespuestaRadicado.HasValue;
            var hasRange = request.DesdeIdRespuestaRadicado.HasValue || request.HastaIdRespuestaRadicado.HasValue;
            if (!hasStable && !hasId && !hasRange)
            {
                return Validation("selection", "Debe indicar idRespuestaRadicado, stableSourceIds o rango", context.RequestId);
            }

            if (hasRange && (!request.DesdeIdRespuestaRadicado.HasValue || !request.HastaIdRespuestaRadicado.HasValue))
            {
                return Validation("rango", "Debe indicar desdeIdRespuestaRadicado y hastaIdRespuestaRadicado", context.RequestId);
            }

            if (request.IdRespuestaRadicado.GetValueOrDefault() < 0
                || request.DesdeIdRespuestaRadicado.GetValueOrDefault() < 0
                || request.HastaIdRespuestaRadicado.GetValueOrDefault() < 0)
            {
                return Validation("selection", "Los identificadores deben ser positivos", context.RequestId);
            }

            if (hasRange && request.HastaIdRespuestaRadicado!.Value < request.DesdeIdRespuestaRadicado!.Value)
            {
                return Validation("rango", "hastaIdRespuestaRadicado debe ser mayor o igual a desdeIdRespuestaRadicado", context.RequestId);
            }

            if (hasRange && request.HastaIdRespuestaRadicado!.Value - request.DesdeIdRespuestaRadicado!.Value > MaxRangeWidth)
            {
                return Validation("rango", $"El rango sincronico no puede superar {MaxRangeWidth} respuestas", context.RequestId);
            }

            return Success(new RespuestaHistoricalDocumentExtractionRunResponseDto { RequestId = context.RequestId }, "OK", context.RequestId, "valid");
        }

        private static string CreateOperationId(string mode)
        {
            return $"ctx-hist-index-{mode}-{DateTime.UtcNow:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..60];
        }

        private static AppResponses<List<RespuestaHistoricalDocumentIndexRecord>> Success(
            List<RespuestaHistoricalDocumentIndexRecord> data,
            string requestId,
            string status)
        {
            return new AppResponses<List<RespuestaHistoricalDocumentIndexRecord>>
            {
                success = true,
                message = data.Count == 0 ? "Sin resultados" : "OK",
                data = data,
                meta = new AppMeta { Status = status, RequestId = requestId, Total = data.Count },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto> Success(
            RespuestaHistoricalDocumentExtractionRunResponseDto data,
            string message,
            string requestId,
            string status)
        {
            return new AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = status, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto> Validation(
            string field,
            string message,
            string requestId)
        {
            return Failure(string.Empty, requestId, "CTX_HIST_DOC_INVALID_REQUEST", message, field);
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto> Failure(
            string operationId,
            string requestId,
            string code,
            string? message,
            string? field = null)
        {
            return Failure(new RespuestaHistoricalDocumentExtractionRunResponseDto
            {
                RequestId = requestId,
                OperationId = operationId,
                Status = "rejected",
                Failed = 1
            }, requestId, code, message, field);
        }

        private static AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto> Failure(
            RespuestaHistoricalDocumentExtractionRunResponseDto data,
            string requestId,
            string code,
            string? message,
            string? field = null)
        {
            var safeMessage = Sanitize(message);
            return new AppResponses<RespuestaHistoricalDocumentExtractionRunResponseDto>
            {
                success = false,
                message = $"{safeMessage}. Code={code}. RequestId={requestId}",
                data = data,
                meta = new AppMeta { Status = "failed", RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = "DocumentExtraction",
                        Code = code,
                        Field = field ?? "contextoHistoricoDocumentExtraction",
                        Message = safeMessage,
                        UserMessage = "No fue posible ejecutar la extraccion documental del contexto historico."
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
