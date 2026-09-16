namespace MiApp.Services.Service.Email.Queue;

public sealed class EmailQueueOptions
{
    public string QueueName { get; set; } = "correo.enviar.v1";
    public string DeadLetterQueueName { get; set; } = "correo.enviar.dlq.v1";
    public int MaxRetries { get; set; } = 3;
    public int PrefetchCount { get; set; } = 16;
    public bool IsValid() => !string.IsNullOrWhiteSpace(QueueName) && !string.IsNullOrWhiteSpace(DeadLetterQueueName) && MaxRetries >= 0 && PrefetchCount > 0;
}
