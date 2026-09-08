namespace MiApp.Services.Service.DocumentProcessing.Ocr.Workers
{
    public static class OcrJobStatuses
    {
        public const string Queued = "queued";
        public const string Processing = "processing";
        public const string Ready = "ready";
        public const string Failed = "failed";
        public const string LowQuality = "low_quality";
        public const string RetryPending = "retry_pending";
        public const string Cancelled = "cancelled";
    }

    public sealed class OcrQueuedJob
    {
        public long OcrJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string? ProfileKey { get; set; }
        public int AttemptCount { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? LastAttemptAt { get; set; }
        public string? SelectedConfigJson { get; set; }
    }

    public sealed class CreateOcrQueueJobRequest
    {
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? InputFileSizeBytes { get; set; }
        public string Provider { get; set; } = string.Empty;
        public long? ProfileConfigId { get; set; }
        public string? SelectedConfigJson { get; set; }
        public string Priority { get; set; } = "normal";
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OcrWorkerExecutionRequest
    {
        public long OcrJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? InputFileSizeBytes { get; set; }
        public string Provider { get; set; } = string.Empty;
        public long? ProfileConfigId { get; set; }
        public string? SelectedConfigJson { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public CancellationToken CancellationToken { get; set; }
    }

    public sealed class OcrWorkerExecutionResult
    {
        public long OcrJobId { get; set; }
        public string FinalStatus { get; set; } = OcrJobStatuses.Failed;
        public decimal? MeanConfidence { get; set; }
        public int? TextLength { get; set; }
        public int? PageCount { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public TimeSpan Duration { get; set; }
        public IReadOnlyList<long> ArtifactIds { get; set; } = Array.Empty<long>();
    }

    public sealed class OcrRetryRequest
    {
        public long OcrJobId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool ForceRetryReady { get; set; }
        public string RequestedBy { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
    }

    public sealed class OcrCancelRequest
    {
        public long OcrJobId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
    }

    public sealed class OcrOperationalReportRequest
    {
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
        public string? Status { get; set; }
        public string? Provider { get; set; }
        public string? ProfileKey { get; set; }
        public string? ErrorCode { get; set; }
        public string? OperationId { get; set; }
        public string? StableSourceId { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public ulong LargeDocumentThresholdBytes { get; set; } = 50 * 1024 * 1024;
    }

    public sealed class OcrOperationalReport
    {
        public int Total { get; set; }
        public OcrStatusSummary StatusSummary { get; set; } = new();
        public IReadOnlyList<OcrErrorSummary> ErrorsByCode { get; set; } = Array.Empty<OcrErrorSummary>();
        public IReadOnlyList<OcrProviderSummary> ByProvider { get; set; } = Array.Empty<OcrProviderSummary>();
        public IReadOnlyList<OcrProfileSummary> ByProfile { get; set; } = Array.Empty<OcrProfileSummary>();
        public double? AverageDurationMs { get; set; }
        public int LargeDocuments { get; set; }
        public DateTime GeneratedAt { get; set; }
    }

    public sealed class OcrStatusSummary
    {
        public int Queued { get; set; }
        public int Processing { get; set; }
        public int Ready { get; set; }
        public int Failed { get; set; }
        public int LowQuality { get; set; }
        public int RetryPending { get; set; }
        public int Cancelled { get; set; }
    }

    public sealed class OcrErrorSummary
    {
        public string ErrorCode { get; set; } = string.Empty;
        public int Count { get; set; }
        public string? LastErrorMessage { get; set; }
    }

    public sealed class OcrProviderSummary
    {
        public string Provider { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public sealed class OcrProfileSummary
    {
        public string ProfileKey { get; set; } = string.Empty;
        public int Count { get; set; }
    }
}
