namespace MiApp.Services.Service.Email.Queue;

public sealed class EmailQueueOptions
{
    public string LogicalQueueName { get; set; } = "email-dispatch";
    public string QueueName { get; set; } = string.Empty;
    public string DeadLetterQueueName { get; set; } = string.Empty;
    public int? MaxRetries { get; set; }
    public int? RetryDelaySeconds { get; set; }
    public int PrefetchCount { get; set; } = 16;
    // PrefetchCount historically controlled concurrency. Preserve that fallback; real prefetch is opt-in.
    public int? MaxConcurrentCalls { get; set; }
    public int? BrokerPrefetchCount { get; set; }
    public int? MaxProcessingAttempts { get; set; }
    public int HandlerTimeoutSeconds { get; set; } = 120;
    public int MaxAutoLockRenewalSeconds { get; set; } = 180;
    public int ShutdownTimeoutSeconds { get; set; } = 30;
    public int EffectiveMaxDeliveries => Math.Max(1, MaxRetries ?? 1);
    public int EffectiveMaxProcessingAttempts => Math.Max(1, MaxProcessingAttempts ?? MaxRetries ?? 1);
    public int EffectiveMaxConcurrentCalls => MaxConcurrentCalls ?? PrefetchCount;
    public int EffectivePrefetchCount => BrokerPrefetchCount ?? 0;
    public int RecoveryIntervalSeconds { get; set; } = 30;
    public int RecoveryStaleAfterSeconds { get; set; } = 900;
    public int RecoveryPageSize { get; set; } = 50;
    public bool UseAzureServiceBus { get; set; }
    public string? ConnectionString { get; set; }
    public string? FullyQualifiedNamespace { get; set; }

    public bool IsValid() => LogicalQueueName == "email-dispatch" && (!UseAzureServiceBus ||
        (!string.IsNullOrWhiteSpace(QueueName) && MaxRetries is >= 0 && RetryDelaySeconds is >= 0 &&
         !string.IsNullOrWhiteSpace(ConnectionString))) && PrefetchCount is > 0 and <= 1024
        && (MaxConcurrentCalls is null or > 0 and <= 1024)
        && (BrokerPrefetchCount is null or >= 0 and <= 10000)
        && (MaxProcessingAttempts is null or > 0 and <= 10000)
        && HandlerTimeoutSeconds is > 0 and <= 3600
        && MaxAutoLockRenewalSeconds >= HandlerTimeoutSeconds && MaxAutoLockRenewalSeconds <= 7200
        && ShutdownTimeoutSeconds is > 0 and <= 120
        && (RetryDelaySeconds ?? 0) < HandlerTimeoutSeconds && RecoveryIntervalSeconds > 0 && RecoveryPageSize > 0 && RecoveryStaleAfterSeconds >= 60;
}