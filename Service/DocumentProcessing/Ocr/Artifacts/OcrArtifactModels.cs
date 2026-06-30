namespace MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts
{
    public static class OcrArtifactTypes
    {
        public const string OcrPdf = "ocr_pdf";
        public const string PdfaPdf = "pdfa_pdf";
        public const string PlainText = "plain_text";
        public const string QualityReport = "quality_report";
        public const string ArtifactManifest = "artifact_manifest";
        public const string StdoutLog = "stdout_log";
        public const string StderrLog = "stderr_log";
        public const string NormalizedImage = "normalized_image";
        public const string PdfaValidationReport = "pdfa_validation_report";

        public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            OcrPdf,
            PdfaPdf,
            PlainText,
            QualityReport,
            ArtifactManifest,
            StdoutLog,
            StderrLog,
            NormalizedImage,
            PdfaValidationReport
        };
    }

    public static class OcrPdfaFailureActions
    {
        public const string FailJob = "fail_job";
        public const string DeliverPdfWithAlert = "deliver_pdf_with_alert";
        public const string KeepTextOnly = "keep_text_only";
    }

    public sealed class OcrArtifactDescriptor
    {
        public long? ArtifactId { get; set; }
        public long OcrJobId { get; set; }
        public string ArtifactType { get; set; } = string.Empty;
        public string InternalPath { get; set; } = string.Empty;
        public string StorageProvider { get; set; } = "FileSystem";
        public string StorageRootKey { get; set; } = "OCR_ARTIFACTS";
        public string RelativePath { get; set; } = string.Empty;
        public string? ArtifactHash { get; set; }
        public ulong? SizeBytes { get; set; }
        public string? MimeType { get; set; }
        public string RetentionPolicy { get; set; } = "default";
        public bool IsPubliclyAddressable { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class OcrArtifactStoreRequest
    {
        public long OcrJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string ArtifactType { get; set; } = string.Empty;
        public string SourceFilePath { get; set; } = string.Empty;
        public string? Content { get; set; }
        public string? FileName { get; set; }
        public string Context { get; set; } = "DOCUMENT_PROCESSING";
        public string RetentionPolicy { get; set; } = "default";
        public string? MimeType { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OcrArtifactStoreResult
    {
        public bool Success { get; set; }
        public OcrArtifactDescriptor? Artifact { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OcrPdfDeliveryPolicyRequest
    {
        public long OcrJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string OutputPdfMode { get; set; } = "pdf";
        public string? PdfaVersion { get; set; }
        public bool ValidatePdfa { get; set; }
        public string PdfaFailureAction { get; set; } = OcrPdfaFailureActions.DeliverPdfWithAlert;
        public string? OcrPdfPath { get; set; }
        public string? PlainTextPath { get; set; }
        public string? QualityReportPath { get; set; }
        public OcrPdfaValidationResult? PdfaValidation { get; set; }
    }

    public sealed class OcrPdfDeliveryPolicyResult
    {
        public string Status { get; set; } = "ready";
        public bool PdfaRequested { get; set; }
        public bool PdfaReady { get; set; }
        public bool HasAlert { get; set; }
        public string? AlertCode { get; set; }
        public string? ErrorCode { get; set; }
        public IReadOnlyList<OcrArtifactDescriptor> Artifacts { get; set; } = Array.Empty<OcrArtifactDescriptor>();
    }

    public sealed class OcrPdfaValidationRequest
    {
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string PdfaPath { get; set; } = string.Empty;
        public string? PdfaVersion { get; set; }
        public string? ValidationTool { get; set; }
        public string? ReportPath { get; set; }
    }

    public sealed class OcrPdfaValidationResult
    {
        public bool IsValid { get; set; }
        public string? PdfaVersion { get; set; }
        public string? ValidationTool { get; set; }
        public string? ReportPath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OcrRetentionDecision
    {
        public string RetentionPolicy { get; set; } = "default";
        public bool KeepOcrPdf { get; set; }
        public bool KeepPdfaPdf { get; set; }
        public bool KeepPlainText { get; set; }
        public bool KeepQualityReport { get; set; }
        public bool KeepStdoutLog { get; set; }
        public bool KeepStderrLog { get; set; }
        public bool KeepTemporaryFiles { get; set; }
        public string? Reason { get; set; }
    }

    public sealed class OcrArtifactManifest
    {
        public long OcrJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string StorageProvider { get; set; } = "FileSystem";
        public string StorageRootKey { get; set; } = "OCR_ARTIFACTS";
        public string RelativePath { get; set; } = string.Empty;
        public IReadOnlyList<OcrArtifactDescriptor> Artifacts { get; set; } = Array.Empty<OcrArtifactDescriptor>();
        public DateTime GeneratedAt { get; set; }
    }

    public sealed class OcrTextChunkResult
    {
        public bool Success { get; set; }
        public int ChunkCount { get; set; }
        public int CoveredCharacters { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
