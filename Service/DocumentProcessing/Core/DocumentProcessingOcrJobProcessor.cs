using MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts;
using MiApp.Services.Service.DocumentProcessing.Ocr.Workers;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using MiApp.Services.Service.DocumentProcessing.Ocr.Configuration;

namespace MiApp.Services.Service.DocumentProcessing.Core
{
    public sealed class DocumentProcessingOcrJobProcessor : IOcrJobProcessor
    {
        private readonly IRespuestaHistoricalOcrEngine _engine;
        private readonly IOcrArtifactStore _artifactStore;
        private readonly IOcrTextChunkService _textChunkService;
        private readonly ILogger<DocumentProcessingOcrJobProcessor> _logger;

        public DocumentProcessingOcrJobProcessor(
            IRespuestaHistoricalOcrEngine engine,
            IOcrArtifactStore artifactStore,
            IOcrTextChunkService textChunkService,
            ILogger<DocumentProcessingOcrJobProcessor> logger)
        {
            _engine = engine;
            _artifactStore = artifactStore;
            _textChunkService = textChunkService;
            _logger = logger;
        }

        /// <summary>Ejecuta OCR y persiste artefactos/chunks con la procedencia física publicada por el engine.</summary>
        /// <param name="request">Snapshot del trabajo autorizado y sus salidas.</param>
        /// <param name="cancellationToken">Cancelación del proveedor y fragmentación.</param>
        /// <returns>Estado y artefactos del trabajo o diagnóstico controlado, sin inferir páginas desconocidas.</returns>
        /// <remarks>LEG-07: ProcessAsync mantiene el contrato IOcrJobProcessor consumido por el worker.</remarks>
        public async Task<OcrWorkerExecutionResult> ProcessAsync(
            OcrWorkerExecutionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(request.InputFilePath))
            {
                return Fail(request, "DOCPROC_OCR_INPUT_REQUIRED", "Ruta de entrada OCR requerida.");
            }

            var input = new RespuestaHistoricalOcrRequest
            {
                FilePath = request.InputFilePath,
                Extension = Path.GetExtension(request.InputFilePath),
                OperationId = request.OperationId,
                RequestId = request.OperationId,
                OcrProvider = request.Provider,
                StableSourceId = request.StableSourceId,
                DocumentContextId = request.OcrJobId,
                IdDocumento = request.OcrJobId,
                Gabinete = "DocumentProcessing",
                MaxChars = 120_000
            };
            RespuestaHistoricalOcrResult result;
            if (request.OperationId.StartsWith("storage-dispatch:", StringComparison.Ordinal)
                && request.StableSourceId.StartsWith("storage-file:", StringComparison.Ordinal))
            {
                OcrConfigurationSnapshot? snapshot;
                try { snapshot = JsonSerializer.Deserialize<OcrConfigurationSnapshot>(request.SelectedConfigJson ?? "null", new JsonSerializerOptions(JsonSerializerDefaults.Web)); }
                catch (JsonException) { return Fail(request, "STORAGE_PROCESSING_OCR_CONFIGURATION_INVALID", "La configuración OCR del trabajo no es válida."); }
                if (snapshot is null || snapshot.UsedFallback || snapshot.ProfileConfigId is null || snapshot.ProfileConfigId != request.ProfileConfigId
                    || string.IsNullOrWhiteSpace(snapshot.Languages) || snapshot.TimeoutSeconds < 1
                    || !string.Equals(snapshot.Provider, request.Provider, StringComparison.OrdinalIgnoreCase)
                    || _engine is not IConfiguredRespuestaHistoricalOcrEngine configured)
                    return Fail(request, "STORAGE_PROCESSING_OCR_CONFIGURATION_INVALID", "La configuración OCR del trabajo no es válida.");
                result = await configured.ExtractConfiguredAsync(input, snapshot, cancellationToken);
            }
            else result = await _engine.ExtractAsync(input, cancellationToken);

            var finalStatus = OcrJobStatuses.Ready;
            if (!result.Success && IsLowConfidenceWithText(result))
            {
                finalStatus = OcrJobStatuses.LowQuality;
            }
            else if (!result.Success)
            {
                _logger.LogWarning(
                    "docproc_ocr_failed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} errorCode={ErrorCode}",
                    request.OperationId,
                    request.StableSourceId,
                    request.OcrJobId,
                    result.ErrorCode);

                return new OcrWorkerExecutionResult
                {
                    OcrJobId = request.OcrJobId,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = result.ErrorCode ?? "DOCPROC_OCR_FAILED",
                    ErrorMessage = result.ErrorMessage ?? "OCR no pudo procesar el documento.",
                    Duration = TimeSpan.FromMilliseconds(result.DurationMs)
                };
            }

            var artifact = await _artifactStore.StoreAsync(new OcrArtifactStoreRequest
            {
                OcrJobId = request.OcrJobId,
                OperationId = request.OperationId,
                StableSourceId = request.StableSourceId,
                ArtifactType = OcrArtifactTypes.PlainText,
                Content = result.Text ?? string.Empty,
                FileName = "plain_text.txt",
                Context = "DOCUMENT_PROCESSING",
                RetentionPolicy = "default",
                MimeType = "text/plain",
                DefaultDbAlias = request.DefaultDbAlias,
                Usuario = request.Usuario
            }, cancellationToken);

            if (!artifact.Success || artifact.Artifact?.ArtifactId == null)
            {
                return new OcrWorkerExecutionResult
                {
                    OcrJobId = request.OcrJobId,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = artifact.ErrorCode ?? "DOCPROC_OCR_ARTIFACT_FAILED",
                    ErrorMessage = artifact.ErrorMessage ?? "No fue posible persistir el artefacto OCR.",
                    Duration = TimeSpan.FromMilliseconds(result.DurationMs)
                };
            }

            var chunkResult = await _textChunkService.CrearFragmentosPorPaginaAsync(
                request.OcrJobId,
                artifact.Artifact.ArtifactId.Value,
                result.Text ?? string.Empty,
                result.Paginas,
                request.DefaultDbAlias,
                request.Usuario,
                cancellationToken);

            if (!chunkResult.Success)
            {
                return new OcrWorkerExecutionResult
                {
                    OcrJobId = request.OcrJobId,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = chunkResult.ErrorCode ?? "DOCPROC_OCR_CHUNK_FAILED",
                    ErrorMessage = chunkResult.ErrorMessage ?? "No fue posible segmentar el resultado OCR.",
                    Duration = TimeSpan.FromMilliseconds(result.DurationMs)
                };
            }

            var manifest = await _artifactStore.WriteManifestAsync(
                request.OcrJobId,
                request.OperationId,
                request.StableSourceId,
                request.DefaultDbAlias,
                request.Usuario,
                cancellationToken);

            if (!manifest.Success || manifest.Artifact?.ArtifactId == null)
            {
                return new OcrWorkerExecutionResult
                {
                    OcrJobId = request.OcrJobId,
                    FinalStatus = OcrJobStatuses.Failed,
                    ErrorCode = manifest.ErrorCode ?? "DOCPROC_OCR_MANIFEST_FAILED",
                    ErrorMessage = manifest.ErrorMessage ?? "No fue posible persistir el manifest OCR.",
                    Duration = TimeSpan.FromMilliseconds(result.DurationMs)
                };
            }

            _logger.LogInformation(
                "docproc_ocr_completed operationId={OperationId} stableSourceId={StableSourceId} ocrJobId={OcrJobId} artifactId={ArtifactId} manifestArtifactId={ManifestArtifactId} chunkCount={ChunkCount} textLength={TextLength} durationMs={DurationMs}",
                request.OperationId,
                request.StableSourceId,
                request.OcrJobId,
                artifact.Artifact.ArtifactId.Value,
                manifest.Artifact.ArtifactId.Value,
                chunkResult.ChunkCount,
                result.Text?.Length ?? 0,
                result.DurationMs);

            return new OcrWorkerExecutionResult
            {
                OcrJobId = request.OcrJobId,
                FinalStatus = finalStatus,
                MeanConfidence = result.MeanConfidence,
                TextLength = result.Text?.Length ?? 0,
                Duration = TimeSpan.FromMilliseconds(result.DurationMs),
                ArtifactIds = new[] { artifact.Artifact.ArtifactId.Value, manifest.Artifact.ArtifactId.Value }
            };
        }

        private static OcrWorkerExecutionResult Fail(
            OcrWorkerExecutionRequest request,
            string errorCode,
            string errorMessage)
        {
            return new OcrWorkerExecutionResult
            {
                OcrJobId = request.OcrJobId,
                FinalStatus = OcrJobStatuses.Failed,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                Duration = TimeSpan.Zero
            };
        }

        private static bool IsLowConfidenceWithText(RespuestaHistoricalOcrResult result)
        {
            return string.Equals(result.ErrorCode, "CTX_HIST_OCR_LOW_CONFIDENCE", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(result.Text);
        }
    }
}
