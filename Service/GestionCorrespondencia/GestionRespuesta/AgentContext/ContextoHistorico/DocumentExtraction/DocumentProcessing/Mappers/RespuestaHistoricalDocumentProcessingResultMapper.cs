using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Mappers
{
    public sealed class RespuestaHistoricalDocumentProcessingResultMapper
    {
        public RespuestaHistoricalDocumentProcessingResult FromAccepted(
            RespuestaHistoricalDocumentProcessingRequest request,
            DocumentProcessingJobAccepted accepted)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (accepted == null)
            {
                throw new ArgumentNullException(nameof(accepted));
            }

            return new RespuestaHistoricalDocumentProcessingResult
            {
                Success = accepted.Accepted,
                IdRespuestaRadicado = request.IdRespuestaRadicado,
                IdAnexoRespuesta = request.IdAnexoRespuesta,
                StableSourceId = request.StableSourceId,
                DocprocJobId = accepted.JobId,
                ProcessorType = accepted.ProcessorType,
                NormalizedStatus = MapStatus(accepted.Status),
                OriginalStatus = accepted.Status,
                ErrorCode = accepted.Accepted ? null : "CTX_HIST_DOCPROC_NOT_ACCEPTED",
                UserMessage = accepted.Accepted ? null : "Document Processing no acepto la solicitud."
            };
        }

        public RespuestaHistoricalDocumentProcessingResult FromStatus(
            RespuestaHistoricalDocumentProcessingRequest request,
            DocumentProcessingJobStatus status)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (status == null)
            {
                throw new ArgumentNullException(nameof(status));
            }

            var error = status.Errors.FirstOrDefault();
            var normalized = MapStatus(status.Status);
            return new RespuestaHistoricalDocumentProcessingResult
            {
                Success = normalized is RespuestaHistoricalDocumentExtractionStatuses.Ready
                    or RespuestaHistoricalDocumentExtractionStatuses.PendingOcr
                    or RespuestaHistoricalDocumentExtractionStatuses.LowQuality
                    or RespuestaHistoricalDocumentExtractionStatuses.Unsupported
                    or RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate,
                IdRespuestaRadicado = request.IdRespuestaRadicado,
                IdAnexoRespuesta = request.IdAnexoRespuesta,
                StableSourceId = string.IsNullOrWhiteSpace(status.StableSourceId) ? request.StableSourceId : status.StableSourceId,
                DocprocJobId = status.JobId,
                ProcessorType = status.ProcessorType,
                ProcessorJobId = status.ProcessorJobId,
                NormalizedStatus = normalized,
                OriginalStatus = status.Status,
                ErrorCode = error?.Code,
                UserMessage = error?.UserMessage,
                Artifacts = status.Artifacts.Select(x => new RespuestaHistoricalDocumentProcessingArtifactRef
                {
                    DocprocArtifactId = x.ArtifactId,
                    ArtifactType = x.Type,
                    LogicalRef = x.AccessPolicy,
                    ArtifactHash = x.ArtifactHash,
                    SizeBytes = x.SizeBytes,
                    MimeType = x.MimeType,
                    ArtifactPath = x.ArtifactPath
                }).ToList()
            };
        }

        public string MapStatus(string? documentProcessingStatus)
        {
            return documentProcessingStatus?.Trim().ToLowerInvariant() switch
            {
                DocumentProcessingStatuses.Ready => RespuestaHistoricalDocumentExtractionStatuses.Ready,
                DocumentProcessingStatuses.Unsupported => RespuestaHistoricalDocumentExtractionStatuses.Unsupported,
                DocumentProcessingStatuses.Failed => RespuestaHistoricalDocumentExtractionStatuses.Failed,
                DocumentProcessingStatuses.Cancelled => RespuestaHistoricalDocumentExtractionStatuses.Failed,
                "skipped_duplicate" => RespuestaHistoricalDocumentExtractionStatuses.SkippedDuplicate,
                "pending_dependency" => RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                "pending_ocr" => RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                "warning" => RespuestaHistoricalDocumentExtractionStatuses.LowQuality,
                DocumentProcessingStatuses.LowQuality => RespuestaHistoricalDocumentExtractionStatuses.LowQuality,
                DocumentProcessingStatuses.Queued => RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                DocumentProcessingStatuses.Processing => RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                DocumentProcessingStatuses.RetryPending => RespuestaHistoricalDocumentExtractionStatuses.PendingOcr,
                _ => RespuestaHistoricalDocumentExtractionStatuses.Failed
            };
        }
    }
}
