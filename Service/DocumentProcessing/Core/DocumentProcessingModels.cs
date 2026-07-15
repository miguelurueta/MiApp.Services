namespace MiApp.Services.Service.DocumentProcessing.Core
{
    public static class DocumentProcessingSources
    {
        public const string TemporaryUpload = "temporary-upload";
        public const string StoredDocument = "stored-document";
        public const string PhysicalPath = "physical-path";
    }

    public static class DocumentProcessingProcessors
    {
        public const string Ocr = "OCR";
        public const string Office = "OFFICE";
        public const string PdfText = "PDF_TEXT";
        public const string Unsupported = "UNSUPPORTED";
    }

    public static class DocumentProcessingStatuses
    {
        public const string Queued = "queued";
        public const string Processing = "processing";
        public const string Ready = "ready";
        public const string Failed = "failed";
        public const string Unsupported = "unsupported";
        public const string LowQuality = "low_quality";
        public const string RetryPending = "retry_pending";
        public const string Cancelled = "cancelled";
    }

    public sealed class DocumentProcessingCreateRequest
    {
        public string Source { get; set; } = string.Empty;
        public string? RutaTemporalId { get; set; }
        public string? ArchivoTemporalId { get; set; }
        public StoredDocumentReference? StoredDocument { get; set; }
        public string? FilePath { get; set; }
        public string? StableSourceId { get; set; }
        public string? RequestedProfileKey { get; set; }
        public IReadOnlyList<string> RequestedOutput { get; set; } = Array.Empty<string>();
        public string Priority { get; set; } = "normal";
        public Dictionary<string, string>? Metadata { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public int? UsuarioId { get; set; }
    }

    public sealed class StoredDocumentReference
    {
        public string Gabinete { get; set; } = string.Empty;
        public long IdDocumento { get; set; }
        public string? Alias { get; set; }
        public string? StableSourceId { get; set; }
    }

    public sealed class DocumentProcessingJobAccepted
    {
        public long JobId { get; set; }
        public string Status { get; set; } = string.Empty;
        public string ProcessorType { get; set; } = string.Empty;
        public bool Accepted { get; set; }
        public string StatusUrl { get; set; } = string.Empty;
    }

    public sealed class DocumentProcessingJobStatus
    {
        public long JobId { get; set; }
        public string Status { get; set; } = string.Empty;
        public string ProcessorType { get; set; } = string.Empty;
        public long? ProcessorJobId { get; set; }
        public string StableSourceId { get; set; } = string.Empty;
        public IReadOnlyList<string> DeliveryTypes { get; set; } = Array.Empty<string>();
        public DocumentProcessingQuality? Quality { get; set; }
        public IReadOnlyList<DocumentProcessingArtifactView> Artifacts { get; set; } = Array.Empty<DocumentProcessingArtifactView>();
        public IReadOnlyList<DocumentProcessingError> Errors { get; set; } = Array.Empty<DocumentProcessingError>();
    }

    public sealed class DocumentProcessingQuality
    {
        public int? TextLength { get; set; }
        public decimal? MeanConfidence { get; set; }
        public bool RequiresReview { get; set; }
    }

    public sealed class DocumentProcessingArtifactView
    {
        public long ArtifactId { get; set; }
        public string Type { get; set; } = string.Empty;
        public string AccessPolicy { get; set; } = string.Empty;
        public string ArtifactPath { get; set; } = string.Empty;
        public string? ArtifactHash { get; set; }
        public ulong? SizeBytes { get; set; }
        public string? MimeType { get; set; }
    }

    public sealed class DocumentProcessingError
    {
        public string Code { get; set; } = string.Empty;
        public string UserMessage { get; set; } = string.Empty;
    }

    public sealed class DocumentProcessingSourceResolution
    {
        public bool Success { get; set; }
        public string SourceType { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string FileExtension { get; set; } = string.Empty;
        public string? DetectedMimeType { get; set; }
        public ulong? FileSizeBytes { get; set; }
        public string? InputFileHash { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OcrProcessorAdapterRequest
    {
        public long DocprocJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string FileExtension { get; set; } = string.Empty;
        public string? DetectedMimeType { get; set; }
        public ulong? FileSizeBytes { get; set; }
        public string? RequestedProfileKey { get; set; }
        public IReadOnlyDictionary<string, string>? Metadata { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
    }

    public sealed class OcrProcessorAdapterResult
    {
        public long DocprocJobId { get; set; }
        public long? OcrJobId { get; set; }
        public string ProcessorType { get; set; } = DocumentProcessingProcessors.Ocr;
        public string Status { get; set; } = DocumentProcessingStatuses.Failed;
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public decimal? MeanConfidence { get; set; }
        public int? TextLength { get; set; }
        public int? PageCount { get; set; }
        public IReadOnlyList<OcrArtifactReflectionRequest> Artifacts { get; set; } = Array.Empty<OcrArtifactReflectionRequest>();
        public IReadOnlyDictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OcrArtifactReflectionRequest
    {
        public long DocprocJobId { get; set; }
        public long OcrArtifactId { get; set; }
        public string ArtifactType { get; set; } = string.Empty;
        public string InternalArtifactPath { get; set; } = string.Empty;
        public string? ArtifactHash { get; set; }
        public ulong? SizeBytes { get; set; }
        public string? MimeType { get; set; }
        public string AccessPolicy { get; set; } = "owner";
    }

    public sealed class OcrArtifactReflectionResult
    {
        public bool Success { get; set; }
        public long? DocprocArtifactId { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
