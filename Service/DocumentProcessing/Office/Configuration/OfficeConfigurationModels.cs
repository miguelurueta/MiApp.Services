namespace MiApp.Services.Service.DocumentProcessing.Office.Configuration
{
    public sealed class OfficeEffectiveConfiguration
    {
        public string Provider { get; set; } = string.Empty;
        public string ProfileKey { get; set; } = string.Empty;
        public long? EngineConfigId { get; set; }
        public long? ProfileConfigId { get; set; }
        public string FileExtensions { get; set; } = string.Empty;
        public string SupportedExtensions { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; }
        public int MaxParallelJobs { get; set; }
        public bool EnableTextExtraction { get; set; }
        public bool EnableLegacyConversion { get; set; }
        public int MaxChars { get; set; }
        public ulong? MaxConvertedFileBytes { get; set; }
        public string OutputDocumentMode { get; set; } = "none";
        public string ConversionFailureAction { get; set; } = "fail_job";
        public string ArtifactPolicy { get; set; } = "default";
        public string? LibreOfficeExecutablePath { get; set; }
        public string? ArtifactsRoot { get; set; }
        public bool UsedFallback { get; set; }
        public string? FallbackReason { get; set; }
    }

    public sealed class OfficeConfigurationSnapshot
    {
        public string Provider { get; set; } = string.Empty;
        public string ProfileKey { get; set; } = string.Empty;
        public long? EngineConfigId { get; set; }
        public long? ProfileConfigId { get; set; }
        public string FileExtensions { get; set; } = string.Empty;
        public string SupportedExtensions { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; }
        public int MaxParallelJobs { get; set; }
        public bool EnableTextExtraction { get; set; }
        public bool EnableLegacyConversion { get; set; }
        public int MaxChars { get; set; }
        public ulong? MaxConvertedFileBytes { get; set; }
        public string OutputDocumentMode { get; set; } = "none";
        public string ConversionFailureAction { get; set; } = "fail_job";
        public string ArtifactPolicy { get; set; } = "default";
        public string? LibreOfficeExecutablePath { get; set; }
        public string? ArtifactsRoot { get; set; }
        public bool UsedFallback { get; set; }
        public string? FallbackReason { get; set; }
        public DateTime ResolvedAt { get; set; }
    }
}
