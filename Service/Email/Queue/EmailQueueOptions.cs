namespace MiApp.Services.Service.Email.Queue;

public sealed class EmailQueueOptions
{
    public string LogicalQueueName { get; set; } = "email-dispatch";
    public string QueueName { get; set; } = string.Empty;
    public string DeadLetterQueueName { get; set; } = string.Empty;
    public int? MaxRetries { get; set; }
    public int? RetryDelaySeconds { get; set; }
    public int PrefetchCount { get; set; } = 16;
    public int RecoveryIntervalSeconds { get; set; } = 30;
    public int RecoveryStaleAfterSeconds { get; set; } = 900;
    public int RecoveryPageSize { get; set; } = 50;
    public bool UseAzureServiceBus { get; set; }
    public string? ConnectionString { get; set; }
    public string? FullyQualifiedNamespace { get; set; }

    public bool IsValid() => LogicalQueueName == "email-dispatch" && (!UseAzureServiceBus ||
        (!string.IsNullOrWhiteSpace(QueueName) && MaxRetries is >= 0 && RetryDelaySeconds is >= 0 &&
         !string.IsNullOrWhiteSpace(ConnectionString))) && PrefetchCount > 0 && RecoveryIntervalSeconds > 0 && RecoveryPageSize > 0 && RecoveryStaleAfterSeconds >= 60;
}