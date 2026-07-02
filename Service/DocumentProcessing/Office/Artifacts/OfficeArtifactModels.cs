namespace MiApp.Services.Service.DocumentProcessing.Office.Artifacts
{
    public static class OfficeArtifactTypes
    {
        public const string PlainText = "plain_text";
        public const string ConvertedDocx = "converted_docx";
        public const string ConvertedPdf = "converted_pdf";
        public const string ConvertedPdfa = "converted_pdfa";
        public const string ConversionStdoutLog = "conversion_stdout_log";
        public const string ConversionStderrLog = "conversion_stderr_log";
        public const string ConversionManifest = "conversion_manifest";
        public const string PdfaValidationReport = "pdfa_validation_report";
        public const string FailureLog = "failure_log";
        public const string QualityReport = "quality_report";

        public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PlainText,
            ConvertedDocx,
            ConvertedPdf,
            ConvertedPdfa,
            ConversionStdoutLog,
            ConversionStderrLog,
            ConversionManifest,
            PdfaValidationReport,
            FailureLog,
            QualityReport
        };
    }

    public sealed class OfficeArtifactDescriptor
    {
        public long? ArtifactId { get; set; }
        public long OfficeJobId { get; set; }
        public string ArtifactType { get; set; } = string.Empty;
        public string InternalPath { get; set; } = string.Empty;
        public string StorageProvider { get; set; } = "FileSystem";
        public string StorageRootKey { get; set; } = "OFFICE_ARTIFACTS";
        public string RelativePath { get; set; } = string.Empty;
        public string? ArtifactHash { get; set; }
        public ulong? SizeBytes { get; set; }
        public string? MimeType { get; set; }
        public string RetentionPolicy { get; set; } = "default";
        public bool IsPubliclyAddressable { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public sealed class OfficeArtifactStoreRequest
    {
        public long OfficeJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string ArtifactType { get; set; } = string.Empty;
        public string SourceFilePath { get; set; } = string.Empty;
        public string? Content { get; set; }
        public string? FileName { get; set; }
        public string Context { get; set; } = "DOCUMENT_PROCESSING";
        public string RetentionPolicy { get; set; } = "default";
        public bool IsTemporary { get; set; }
        public string? MimeType { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OfficeArtifactStoreResult
    {
        public bool Success { get; set; }
        public OfficeArtifactDescriptor? Artifact { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeRetentionPolicyRequest
    {
        public string ArtifactType { get; set; } = string.Empty;
        public string ArtifactPolicy { get; set; } = "default";
        public string RetentionPolicy { get; set; } = "default";
        public bool IsFailureArtifact { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }

    public sealed class OfficeRetentionDecision
    {
        public string EffectiveRetentionPolicy { get; set; } = "default";
        public bool IsTemporary { get; set; }
        public DateTime? ExpiresAt { get; set; }
        public bool PreserveFailureLogs { get; set; }
    }

    public sealed class OfficeTextChunkResult
    {
        public bool Success { get; set; }
        public int ChunkCount { get; set; }
        public int CoveredCharacters { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }
}
