namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr
{
    public sealed class RespuestaHistoricalOcrOptions
    {
        public bool Enabled { get; set; }
        public string Provider { get; set; } = "TesseractLocal";
        public string TesseractExecutablePath { get; set; } = "tesseract";
        public string OcrMyPdfExecutablePath { get; set; } = "ocrmypdf";
        public string GhostscriptExecutablePath { get; set; } = "gswin64c";
        public string Languages { get; set; } = "spa+eng";
        public string ArtifactsRootPath { get; set; } = "App_Data/AgentContext/ContextoHistorico/OcrArtifacts";
        public int TimeoutSeconds { get; set; } = 120;
        public int MinMeanConfidence { get; set; } = 60;
        public int MinTextLength { get; set; } = 80;
        public int OcrMyPdfJobs { get; set; } = 2;
        public int OcrMyPdfOptimize { get; set; } = 1;
        public bool OcrMyPdfDeskew { get; set; } = true;
        public bool OcrMyPdfForceOcr { get; set; } = true;
        public bool OcrMyPdfRedoOcr { get; set; } = true;
        public bool OcrMyPdfSkipText { get; set; } = true;
        public bool KeepArtifactsOnSuccess { get; set; }
        public bool KeepArtifactsOnFailure { get; set; } = true;
    }

    public sealed class RespuestaHistoricalOcrRequest
    {
        public string FilePath { get; set; } = string.Empty;
        public string Extension { get; set; } = string.Empty;
        public string OperationId { get; set; } = string.Empty;
        public string RequestId { get; set; } = string.Empty;
        public string OcrProvider { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public long DocumentContextId { get; set; }
        public long IdDocumento { get; set; }
        public string Gabinete { get; set; } = string.Empty;
        public int MaxChars { get; set; } = 120_000;
    }

    public sealed class RespuestaHistoricalOcrResult
    {
        public bool Success { get; set; }
        public string Text { get; set; } = string.Empty;
        public string Provider { get; set; } = "TesseractLocal";
        public string Languages { get; set; } = string.Empty;
        public decimal? MeanConfidence { get; set; }
        public long DurationMs { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public bool IsRetryable { get; set; }

        public static RespuestaHistoricalOcrResult Ok(
            string text,
            string provider,
            string languages,
            decimal? meanConfidence,
            long durationMs)
        {
            return new RespuestaHistoricalOcrResult
            {
                Success = true,
                Text = text,
                Provider = provider,
                Languages = languages,
                MeanConfidence = meanConfidence,
                DurationMs = durationMs
            };
        }

        public static RespuestaHistoricalOcrResult Fail(
            string code,
            string message,
            string provider,
            string languages,
            long durationMs,
            bool retryable = true)
        {
            return new RespuestaHistoricalOcrResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message,
                Provider = provider,
                Languages = languages,
                DurationMs = durationMs,
                IsRetryable = retryable
            };
        }
    }
}
