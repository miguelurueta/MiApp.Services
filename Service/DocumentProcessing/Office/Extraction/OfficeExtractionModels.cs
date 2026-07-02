namespace MiApp.Services.Service.DocumentProcessing.Office.Extraction
{
    public static class OfficeJobStatuses
    {
        public const string Queued = "queued";
        public const string Pending = "pending";
        public const string Processing = "processing";
        public const string Ready = "ready";
        public const string Unsupported = "unsupported";
        public const string Failed = "failed";
        public const string LowQuality = "low_quality";
        public const string RetryPending = "retry_pending";
        public const string Cancelled = "cancelled";
        public const string ConverterUnavailable = "converter_unavailable";
        public const string ConversionStarted = "conversion_started";
        public const string ConversionCompleted = "conversion_completed";
        public const string ConversionFailed = "conversion_failed";
        public const string PdfaUnavailable = "pdfa_unavailable";
    }

    public static class OfficeErrorCodes
    {
        public const string UnsupportedExtension = "OFFICE_UNSUPPORTED_EXTENSION";
        public const string LegacyConverterUnavailable = "OFFICE_LEGACY_CONVERTER_UNAVAILABLE";
        public const string ExtractionFailed = "OFFICE_EXTRACTION_FAILED";
        public const string TextQualityLow = "OFFICE_TEXT_QUALITY_LOW";
        public const string FileNotFound = "OFFICE_FILE_NOT_FOUND";
        public const string FileTooLarge = "OFFICE_FILE_TOO_LARGE";
        public const string InvalidSafePath = "OFFICE_INVALID_SAFE_PATH";
        public const string ProfileNotFound = "OFFICE_PROFILE_NOT_FOUND";
        public const string ProviderTimeout = "OFFICE_PROVIDER_TIMEOUT";
        public const string ConversionDisabled = "OFFICE_CONVERSION_DISABLED";
        public const string ConverterUnavailable = "OFFICE_CONVERTER_UNAVAILABLE";
        public const string ConversionFailed = "OFFICE_CONVERSION_FAILED";
        public const string ConversionTimeout = "OFFICE_CONVERSION_TIMEOUT";
        public const string PdfaUnavailable = "OFFICE_PDFA_UNAVAILABLE";
        public const string PdfaValidationFailed = "OFFICE_PDFA_VALIDATION_FAILED";
        public const string ArtifactWriteFailed = "OFFICE_ARTIFACT_WRITE_FAILED";
        public const string ArtifactHashFailed = "OFFICE_ARTIFACT_HASH_FAILED";
        public const string RetentionPolicyNotFound = "OFFICE_RETENTION_POLICY_NOT_FOUND";
        public const string RetentionApplyFailed = "OFFICE_RETENTION_APPLY_FAILED";
    }

    public sealed class OfficeExtractionRequest
    {
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? InputFileSizeBytes { get; set; }
        public string FileExtension { get; set; } = string.Empty;
        public string? RequestedProfileKey { get; set; }
        public int? UsuarioId { get; set; }
        public string? Usuario { get; set; }
        public string? RequestId { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Context { get; set; } = "DOCUMENT_PROCESSING";
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OfficeExtractionResult
    {
        public bool Success { get; set; }
        public long? OfficeJobId { get; set; }
        public long? PlainTextArtifactId { get; set; }
        public int ChunkCount { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string Status { get; set; } = OfficeJobStatuses.Failed;
        public string Provider { get; set; } = string.Empty;
        public string FileExtension { get; set; } = string.Empty;
        public string? ExtractedText { get; set; }
        public int? TextLength { get; set; }
        public int? SheetCount { get; set; }
        public int? PageCount { get; set; }
        public bool TextWasTruncated { get; set; }
        public bool TextChunkingRecommended { get; set; }
        public bool UsedLegacyConversion { get; set; }
        public string? ConvertedFilePath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string? UserMessage { get; set; }
        public long DurationMs { get; set; }
    }

    public sealed class OfficeTextExtractionRequest
    {
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string RequestId { get; set; } = string.Empty;
        public string FilePath { get; set; } = string.Empty;
        public string Extension { get; set; } = string.Empty;
        public int MaxChars { get; set; } = 120_000;
        public bool EnableLegacyConversion { get; set; }
        public ulong? MaxConvertedFileBytes { get; set; }
    }

    public sealed class OfficeTextExtractionResult
    {
        public bool Success { get; set; }
        public string Text { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public int? SheetCount { get; set; }
        public int? PageCount { get; set; }
        public bool TextWasTruncated { get; set; }
        public bool UsedLegacyConversion { get; set; }
        public string? ConvertedFilePath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string TerminalStatus { get; set; } = OfficeJobStatuses.Failed;

        public static OfficeTextExtractionResult Ok(
            string text,
            string provider,
            int? sheetCount = null,
            int? pageCount = null,
            bool textWasTruncated = false,
            bool usedLegacyConversion = false,
            string? convertedFilePath = null)
        {
            return new OfficeTextExtractionResult
            {
                Success = true,
                Text = text,
                Provider = provider,
                SheetCount = sheetCount,
                PageCount = pageCount,
                TextWasTruncated = textWasTruncated,
                UsedLegacyConversion = usedLegacyConversion,
                ConvertedFilePath = convertedFilePath,
                TerminalStatus = OfficeJobStatuses.Ready
            };
        }

        public static OfficeTextExtractionResult Fail(
            string errorCode,
            string errorMessage,
            string terminalStatus,
            string provider = "")
        {
            return new OfficeTextExtractionResult
            {
                Success = false,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                TerminalStatus = terminalStatus,
                Provider = provider
            };
        }
    }
}
