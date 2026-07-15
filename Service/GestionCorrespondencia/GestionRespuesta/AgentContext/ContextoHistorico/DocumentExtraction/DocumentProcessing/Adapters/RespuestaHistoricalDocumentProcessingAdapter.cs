using System.Diagnostics;
using System.Text;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Mappers;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Adapters
{
    public sealed class RespuestaHistoricalDocumentProcessingAdapter : IRespuestaHistoricalDocumentProcessingAdapter
    {
        private readonly IDocumentProcessingService _documentProcessingService;
        private readonly RespuestaHistoricalDocumentProcessingRequestFactory _requestFactory;
        private readonly RespuestaHistoricalDocumentProcessingResultMapper _resultMapper;
        private readonly ILogger<RespuestaHistoricalDocumentProcessingAdapter> _logger;

        public RespuestaHistoricalDocumentProcessingAdapter(
            IDocumentProcessingService documentProcessingService,
            RespuestaHistoricalDocumentProcessingRequestFactory requestFactory,
            RespuestaHistoricalDocumentProcessingResultMapper resultMapper,
            ILogger<RespuestaHistoricalDocumentProcessingAdapter> logger)
        {
            _documentProcessingService = documentProcessingService;
            _requestFactory = requestFactory;
            _resultMapper = resultMapper;
            _logger = logger;
        }

        public async Task<RespuestaHistoricalDocumentProcessingResult> ProcessAsync(
            RespuestaHistoricalDocumentProcessingRequest request,
            CancellationToken cancellationToken = default)
        {
            var validation = Validate(request);
            if (validation != null)
            {
                return validation;
            }

            var sw = Stopwatch.StartNew();
            try
            {
                _logger.LogInformation(
                    "ctx_hist_docproc_request_created requestId={RequestId} operationId={OperationId} idRespuestaRadicado={IdRespuestaRadicado} stableSourceId={StableSourceId} sourceType={SourceType} gabinete={Gabinete} idDocumento={IdDocumento}",
                    request.RequestId,
                    request.OperationId,
                    request.IdRespuestaRadicado,
                    request.StableSourceId,
                    request.SourceType,
                    request.Gabinete,
                    request.IdDocumento);

                var createRequest = _requestFactory.ToDocumentProcessingRequest(request);
                var accepted = await _documentProcessingService.CreateJobAsync(createRequest, cancellationToken);
                var result = _resultMapper.FromAccepted(request, accepted);

                _logger.LogInformation(
                    "ctx_hist_docproc_submitted requestId={RequestId} operationId={OperationId} idRespuestaRadicado={IdRespuestaRadicado} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} processorType={ProcessorType} status={Status}",
                    request.RequestId,
                    request.OperationId,
                    request.IdRespuestaRadicado,
                    request.StableSourceId,
                    result.DocprocJobId,
                    result.ProcessorType,
                    result.NormalizedStatus);

                var status = await WaitForTerminalStatusAsync(accepted.JobId, request.DefaultAlias ?? string.Empty, cancellationToken);
                if (status != null)
                {
                    _logger.LogInformation(
                        "ctx_hist_docproc_mapping_started requestId={RequestId} operationId={OperationId} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} status={Status} processorType={ProcessorType}",
                        request.RequestId,
                        request.OperationId,
                        request.StableSourceId,
                        status.JobId,
                        status.Status,
                        status.ProcessorType);

                    result = _resultMapper.FromStatus(request, status);
                    result.ExtractedText = await TryReadPlainTextAsync(result, cancellationToken);
                }

                sw.Stop();
                _logger.LogInformation(
                    "ctx_hist_docproc_completed requestId={RequestId} operationId={OperationId} idRespuestaRadicado={IdRespuestaRadicado} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} processorType={ProcessorType} durationMs={DurationMs} status={Status} errorCode={ErrorCode}",
                    request.RequestId,
                    request.OperationId,
                    request.IdRespuestaRadicado,
                    request.StableSourceId,
                    result.DocprocJobId,
                    result.ProcessorType,
                    sw.ElapsedMilliseconds,
                    result.NormalizedStatus,
                    result.ErrorCode);

                return result;
            }
            catch (Exception ex)
            {
                sw.Stop();
                var message = ex.Message.Length > 500 ? ex.Message[..500] : ex.Message;
                _logger.LogWarning(
                    ex,
                    "ctx_hist_docproc_failed requestId={RequestId} operationId={OperationId} idRespuestaRadicado={IdRespuestaRadicado} stableSourceId={StableSourceId} durationMs={DurationMs} errorCode={ErrorCode}",
                    request.RequestId,
                    request.OperationId,
                    request.IdRespuestaRadicado,
                    request.StableSourceId,
                    sw.ElapsedMilliseconds,
                    "CTX_HIST_DOCPROC_FAILED");

                return new RespuestaHistoricalDocumentProcessingResult
                {
                    Success = false,
                    IdRespuestaRadicado = request.IdRespuestaRadicado,
                    IdAnexoRespuesta = request.IdAnexoRespuesta,
                    StableSourceId = request.StableSourceId,
                    NormalizedStatus = RespuestaHistoricalDocumentExtractionStatuses.Failed,
                    ErrorCode = "CTX_HIST_DOCPROC_FAILED",
                    UserMessage = message
                };
            }
        }

        private async Task<DocumentProcessingJobStatus?> WaitForTerminalStatusAsync(
            long jobId,
            string defaultAlias,
            CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.AddSeconds(120);
            DocumentProcessingJobStatus? last = null;

            do
            {
                cancellationToken.ThrowIfCancellationRequested();
                last = await _documentProcessingService.GetJobAsync(jobId, defaultAlias, cancellationToken);
                if (last == null || !IsPending(last.Status))
                {
                    return last;
                }

                await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            }
            while (DateTime.UtcNow < deadline);

            return last;
        }

        private static bool IsPending(string? status)
        {
            return status?.Trim().ToLowerInvariant() is DocumentProcessingStatuses.Queued
                or DocumentProcessingStatuses.Processing
                or DocumentProcessingStatuses.RetryPending;
        }

        private async Task<string?> TryReadPlainTextAsync(
            RespuestaHistoricalDocumentProcessingResult result,
            CancellationToken cancellationToken)
        {
            if (!string.Equals(result.NormalizedStatus, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var artifact = result.Artifacts.FirstOrDefault(x =>
                string.Equals(x.ArtifactType, "plain_text", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(x.ArtifactPath));
            if (artifact == null)
            {
                return null;
            }

            try
            {
                var path = Path.GetFullPath(artifact.ArtifactPath!);
                if (!File.Exists(path))
                {
                    _logger.LogWarning(
                        "ctx_hist_docproc_plain_text_missing stableSourceId={StableSourceId} docprocJobId={DocprocJobId} artifactId={ArtifactId}",
                        result.StableSourceId,
                        result.DocprocJobId,
                        artifact.DocprocArtifactId);
                    return null;
                }

                return await File.ReadAllTextAsync(path, Encoding.UTF8, cancellationToken);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                _logger.LogWarning(
                    ex,
                    "ctx_hist_docproc_plain_text_read_failed stableSourceId={StableSourceId} docprocJobId={DocprocJobId} artifactId={ArtifactId}",
                    result.StableSourceId,
                    result.DocprocJobId,
                    artifact.DocprocArtifactId);
                return null;
            }
        }

        private static RespuestaHistoricalDocumentProcessingResult? Validate(RespuestaHistoricalDocumentProcessingRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            if (request.IdRespuestaRadicado <= 0 || string.IsNullOrWhiteSpace(request.OperationId) || string.IsNullOrWhiteSpace(request.StableSourceId))
            {
                return Fail(request, "CTX_HIST_DOCPROC_REQUEST_INVALID", "Solicitud Document Processing incompleta.");
            }

            if (string.Equals(request.SourceType, DocumentProcessingSources.StoredDocument, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrWhiteSpace(request.Gabinete) || request.IdDocumento.GetValueOrDefault() <= 0))
            {
                return Fail(request, "CTX_HIST_DOCPROC_STORED_DOCUMENT_INVALID", "Documento de gabinete incompleto.");
            }

            if (string.Equals(request.SourceType, DocumentProcessingSources.PhysicalPath, StringComparison.OrdinalIgnoreCase)
                && string.IsNullOrWhiteSpace(request.SafePhysicalPath))
            {
                return Fail(request, "CTX_HIST_DOCPROC_PHYSICAL_PATH_INVALID", "Ruta fisica interna no disponible.");
            }

            return null;
        }

        private static RespuestaHistoricalDocumentProcessingResult Fail(
            RespuestaHistoricalDocumentProcessingRequest request,
            string errorCode,
            string userMessage)
        {
            return new RespuestaHistoricalDocumentProcessingResult
            {
                Success = false,
                IdRespuestaRadicado = request.IdRespuestaRadicado,
                IdAnexoRespuesta = request.IdAnexoRespuesta,
                StableSourceId = request.StableSourceId,
                NormalizedStatus = RespuestaHistoricalDocumentExtractionStatuses.Failed,
                ErrorCode = errorCode,
                UserMessage = userMessage
            };
        }
    }
}
