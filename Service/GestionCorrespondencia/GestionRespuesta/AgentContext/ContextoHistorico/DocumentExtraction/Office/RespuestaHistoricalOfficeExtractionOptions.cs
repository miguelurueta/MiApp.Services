namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office
{
    public sealed class RespuestaHistoricalOfficeExtractionOptions
    {
        public bool EnableDocxExtraction { get; set; } = true;
        public bool EnableXlsxExtraction { get; set; } = true;
        public bool EnableLegacyDocConversion { get; set; }
        public string LibreOfficeExecutablePath { get; set; } = string.Empty;
        public string ArtifactsRoot { get; set; } = string.Empty;
        public int ConversionTimeoutSeconds { get; set; } = 60;
        public long MaxConvertedFileBytes { get; set; } = 10 * 1024 * 1024;
        public bool CleanupArtifacts { get; set; } = true;
        public OfficeArtifactStorageOptions ArtifactStorage { get; set; } = new();
        public OfficeTextChunkOptions TextChunking { get; set; } = new();
        public OfficePdfaValidationOptions PdfaValidation { get; set; } = new();
    }

    public sealed class OfficeArtifactStorageOptions
    {
        public string Provider { get; set; } = "FileSystem";
        public string RootKey { get; set; } = "OFFICE_ARTIFACTS";
        public string RootPath { get; set; } = string.Empty;
        public string RelativeBasePath { get; set; } = "OFFICE";
        public bool CreateDirectories { get; set; } = true;
    }

    public sealed class OfficeTextChunkOptions
    {
        public bool Enabled { get; set; } = true;
        public int MaxCharsPerChunk { get; set; } = 4_000;
        public int OverlapChars { get; set; } = 200;
    }

    public sealed class OfficePdfaValidationOptions
    {
        public string ExecutablePath { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; } = 60;
    }

    public sealed class RespuestaHistoricalOfficeTextExtractionRequest
    {
        public string FilePath { get; set; } = string.Empty;
        public string Extension { get; set; } = string.Empty;
        public string OperationId { get; set; } = string.Empty;
        public string RequestId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public long DocumentContextId { get; set; }
        public long IdDocumento { get; set; }
        public int MaxChars { get; set; } = 120_000;
    }

    public sealed class RespuestaHistoricalOfficeTextExtractionResult
    {
        public bool Success { get; set; }
        public string Text { get; set; } = string.Empty;
        public int? PageCount { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string? TerminalStatus { get; set; }

        public static RespuestaHistoricalOfficeTextExtractionResult Ok(string text, int? pageCount = null)
        {
            return new RespuestaHistoricalOfficeTextExtractionResult
            {
                Success = true,
                Text = text,
                PageCount = pageCount
            };
        }

        public static RespuestaHistoricalOfficeTextExtractionResult Fail(
            string errorCode,
            string errorMessage,
            string terminalStatus)
        {
            return new RespuestaHistoricalOfficeTextExtractionResult
            {
                Success = false,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                TerminalStatus = terminalStatus
            };
        }
    }
}
