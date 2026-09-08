namespace MiApp.Services.Service.DocumentProcessing.Ocr.Configuration
{
    public sealed class OcrEffectiveConfiguration
    {
        public string Provider { get; set; } = string.Empty;
        public string ProfileKey { get; set; } = string.Empty;
        public long? EngineConfigId { get; set; }
        public long? ProfileConfigId { get; set; }
        public string SourceKind { get; set; } = string.Empty;
        public string FileExtensions { get; set; } = string.Empty;
        public string Languages { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; }
        public int MaxParallelJobs { get; set; }
        public bool ForceOcr { get; set; }
        public bool RedoOcr { get; set; }
        public bool SkipText { get; set; }
        public bool Deskew { get; set; }
        public int OptimizeLevel { get; set; }
        public int MinTextLength { get; set; }
        public decimal MinMeanConfidence { get; set; }
        public ulong? MaxFileBytes { get; set; }
        public int? MaxPages { get; set; }
        public string OutputPdfMode { get; set; } = "pdf";
        public string? PdfaVersion { get; set; }
        public bool ValidatePdfa { get; set; }
        public string PdfaFailureAction { get; set; } = "fallback_pdf";
        public string? TesseractExecutablePath { get; set; }
        public string? OcrMyPdfExecutablePath { get; set; }
        public string? GhostscriptExecutablePath { get; set; }
        public bool UsedFallback { get; set; }
        public string? FallbackReason { get; set; }
    }

    public sealed class OcrConfigurationSnapshot
    {
        public string Provider { get; set; } = string.Empty;
        public string ProfileKey { get; set; } = string.Empty;
        public long? EngineConfigId { get; set; }
        public long? ProfileConfigId { get; set; }
        public string SourceKind { get; set; } = string.Empty;
        public string FileExtensions { get; set; } = string.Empty;
        public string Languages { get; set; } = string.Empty;
        public int TimeoutSeconds { get; set; }
        public int MaxParallelJobs { get; set; }
        public bool ForceOcr { get; set; }
        public bool RedoOcr { get; set; }
        public bool SkipText { get; set; }
        public bool Deskew { get; set; }
        public int OptimizeLevel { get; set; }
        public int MinTextLength { get; set; }
        public decimal MinMeanConfidence { get; set; }
        public ulong? MaxFileBytes { get; set; }
        public int? MaxPages { get; set; }
        public string OutputPdfMode { get; set; } = "pdf";
        public string? PdfaVersion { get; set; }
        public bool ValidatePdfa { get; set; }
        public string PdfaFailureAction { get; set; } = "fallback_pdf";
        public bool UsedFallback { get; set; }
        public string? FallbackReason { get; set; }
        public DateTime ResolvedAt { get; set; }
    }
}
