namespace MiApp.Services.Service.DocumentProcessing.Office.Artifacts
{
    public static class OfficeArtifactTypes
    {
        public const string PlainText = "plain_text";
        public const string ArtifactManifest = "artifact_manifest";
        public const string ConvertedDocument = "converted_document";
        public const string QualityReport = "quality_report";

        public static readonly IReadOnlySet<string> Allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PlainText,
            ArtifactManifest,
            ConvertedDocument,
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
        public string? MimeType { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
    }

    public sealed class OfficeArtifactStoreResult
    {
        public bool Success { get; set; }
        public OfficeArtifactDescriptor? Artifact { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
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
