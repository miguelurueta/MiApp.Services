using MiApp.Services.Service.DocumentProcessing.Office.Extraction;

namespace MiApp.Services.Service.DocumentProcessing.Office.Workers
{
    public sealed class OfficeQueueJobRequest
    {
        public string OperationId { get; set; } = string.Empty;
        public long? DocprocJobId { get; set; }
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? InputFileSizeBytes { get; set; }
        public string FileExtension { get; set; } = string.Empty;
        public string? RequestedProfileKey { get; set; }
        public IReadOnlyList<string> RequestedOutput { get; set; } = Array.Empty<string>();
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public int? UsuarioId { get; set; }
        public string? RequestId { get; set; }
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class OfficeQueueJobResult
    {
        public bool Success { get; set; }
        public long? OfficeJobId { get; set; }
        public long? DocprocJobId { get; set; }
        public string Status { get; set; } = OfficeJobStatuses.Failed;
        public bool AlreadyExists { get; set; }
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
    }

    public sealed class OfficeRetryRequest
    {
        public long OfficeJobId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public bool ForceRetryReady { get; set; }
        public string RequestedBy { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
    }

    public sealed class OfficeRetryResult
    {
        public bool Success { get; set; }
        public string Status { get; set; } = OfficeJobStatuses.RetryPending;
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
    }

    public sealed class OfficeCancelRequest
    {
        public long OfficeJobId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string RequestedBy { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
    }

    public sealed class OfficeCancelResult
    {
        public bool Success { get; set; }
        public string Status { get; set; } = OfficeJobStatuses.Cancelled;
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
    }

    public sealed class OfficeWorkerExecutionRequest
    {
        public int MaxJobs { get; set; } = 1;
        public string WorkerId { get; set; } = "office-worker";
        public DateTime? Now { get; set; }
        public bool IncludeRetryPending { get; set; } = true;
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
    }

    public sealed class OfficeWorkerExecutionResult
    {
        public int PickedCount { get; set; }
        public int CompletedCount { get; set; }
        public int FailedCount { get; set; }
        public int RetryScheduledCount { get; set; }
        public int CancelledCount { get; set; }
        public string FinalStatus { get; set; } = "no_job";
        public long? OfficeJobId { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public TimeSpan Duration { get; set; }
        public IReadOnlyList<OfficeJobStatusItem> Items { get; set; } = Array.Empty<OfficeJobStatusItem>();
        public IReadOnlyList<long> ArtifactIds { get; set; } = Array.Empty<long>();
    }

    public sealed class OfficeJobProcessorRequest
    {
        public long OfficeJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string InputFilePath { get; set; } = string.Empty;
        public string? InputFileHash { get; set; }
        public ulong? InputFileSizeBytes { get; set; }
        public string FileExtension { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public long? ProfileConfigId { get; set; }
        public string? SelectedConfigJson { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public string Usuario { get; set; } = "system";
        public string? RequestId { get; set; }
        public int? UsuarioId { get; set; }
    }

    public sealed class OfficeOperationalReportRequest
    {
        public DateTime? DateFrom { get; set; }
        public DateTime? DateTo { get; set; }
        public string? Status { get; set; }
        public string? Provider { get; set; }
        public string? ErrorCode { get; set; }
        public string? OperationId { get; set; }
        public string? StableSourceId { get; set; }
        public string DefaultDbAlias { get; set; } = string.Empty;
        public ulong LargeDocumentThresholdBytes { get; set; } = 50 * 1024 * 1024;
    }

    public sealed class OfficePendingJobsRequest
    {
        public string DefaultDbAlias { get; set; } = string.Empty;
        public int MaxBatchSize { get; set; } = 10;
    }

    public sealed class OfficeOperationalReport
    {
        public int Total { get; set; }
        public OfficeStatusSummary StatusSummary { get; set; } = new();
        public IReadOnlyList<OfficeErrorSummary> ErrorsByCode { get; set; } = Array.Empty<OfficeErrorSummary>();
        public IReadOnlyList<OfficeProviderSummary> ByProvider { get; set; } = Array.Empty<OfficeProviderSummary>();
        public IReadOnlyList<OfficeExtensionSummary> ByExtension { get; set; } = Array.Empty<OfficeExtensionSummary>();
        public double? AverageDurationMs { get; set; }
        public int LargeDocuments { get; set; }
        public int TextChunkCount { get; set; }
        public DateTime GeneratedAt { get; set; }
    }

    public sealed class OfficeJobStatusItem
    {
        public long OfficeJobId { get; set; }
        public long? DocprocJobId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string Provider { get; set; } = string.Empty;
        public string? FileExtension { get; set; }
        public int AttemptCount { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public int TextChunkCount { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime? StartedAt { get; set; }
        public DateTime? FinishedAt { get; set; }
    }

    public sealed class OfficeStatusSummary
    {
        public int Queued { get; set; }
        public int Processing { get; set; }
        public int Ready { get; set; }
        public int Failed { get; set; }
        public int RetryPending { get; set; }
        public int Cancelled { get; set; }
        public int Unsupported { get; set; }
        public int LowQuality { get; set; }
        public int ConverterUnavailable { get; set; }
        public int ConversionFailed { get; set; }
    }

    public sealed class OfficeErrorSummary
    {
        public string ErrorCode { get; set; } = string.Empty;
        public int Count { get; set; }
        public string? LastErrorMessage { get; set; }
    }

    public sealed class OfficeRetrySummary
    {
        public int RetryPending { get; set; }
        public int RetriedReady { get; set; }
        public int RetriedFailed { get; set; }
    }

    public sealed class OfficeProviderSummary
    {
        public string Provider { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    public sealed class OfficeExtensionSummary
    {
        public string Extension { get; set; } = string.Empty;
        public int Count { get; set; }
    }
}
