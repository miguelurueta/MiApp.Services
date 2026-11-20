using System.Text.Json;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.Email.Queue;

namespace MiApp.Services.Service.Email.Queue;

public sealed class AzureServiceBusEmailConsumer : ConsumidorMensajesBase, IAsyncDisposable
{
    private static readonly ActivitySource Activities = new("MiApp.Email.Worker");
    private static readonly Meter Metrics = new("MiApp.Email.Worker");
    private static readonly Counter<long> Outcomes = Metrics.CreateCounter<long>("email.worker.outcomes");
    private static readonly Histogram<double> Duration = Metrics.CreateHistogram<double>("email.worker.duration", "ms");
    private readonly ServiceBusClient client;
    private readonly ServiceBusProcessor processor;
    private readonly IServiceScopeFactory scopeFactory;
    private readonly EmailQueueOptions options;
    private readonly string alias;
    private readonly EmailWorkerStatus? status;

    public AzureServiceBusEmailConsumer(IOptions<EmailQueueOptions> options, IServiceScopeFactory scopeFactory,
        ILogger<AzureServiceBusEmailConsumer> logger, IOptions<EmailDispatchOptions> dispatchOptions,
        ServiceBusClient? clientOverride = null, EmailWorkerStatus? status = null) : base(logger)
    {
        this.options = options.Value;
        this.status = status;
        if (!this.options.UseAzureServiceBus || !this.options.IsValid())
            throw new InvalidOperationException("La configuracion de Azure Service Bus no es valida.");
        this.scopeFactory = scopeFactory;
        alias = dispatchOptions.Value.DefaultDbAlias?.Trim() ?? "";
        if (string.IsNullOrWhiteSpace(alias) || alias.Length > 120)
            throw new InvalidOperationException("El alias del despacho no es valido.");
        client = clientOverride ?? new ServiceBusClient(this.options.ConnectionString!);
        processor = client.CreateProcessor(this.options.QueueName, new ServiceBusProcessorOptions {
            AutoCompleteMessages = false,
            PrefetchCount = this.options.EffectivePrefetchCount,
            MaxConcurrentCalls = this.options.EffectiveMaxConcurrentCalls,
            MaxAutoLockRenewalDuration = TimeSpan.FromSeconds(this.options.MaxAutoLockRenewalSeconds) });
        processor.ProcessMessageAsync += ProcessMessageAsync;
        processor.ProcessErrorAsync += error => {
            Logger.LogWarning("Email worker stage=broker errorCode=EMAIL_BROKER_PROCESSING_FAILED");
            return Task.CompletedTask;
        };
    }

    public override async Task ConsumirAsync(CancellationToken ct)
    {
        await processor.StartProcessingAsync(ct);
        status?.SetRunning(true);
        try { await Task.Delay(Timeout.Infinite, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            status?.SetRunning(false);
            using var shutdown = new CancellationTokenSource(TimeSpan.FromSeconds(options.ShutdownTimeoutSeconds));
            await processor.StopProcessingAsync(shutdown.Token);
        }
    }

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(args.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(options.HandlerTimeoutSeconds));
        var ct = deadline.Token;
        var started = Stopwatch.GetTimestamp();
        var parent = Activity.Current?.Context ?? default;
        if (args.Message.ApplicationProperties.TryGetValue("traceparent", out var trace)
            && trace is string traceparent && ActivityContext.TryParse(traceparent, null, out var propagated)) parent = propagated;
        using var activity = Activities.StartActivity("email.process", ActivityKind.Consumer, parent);
        ResultadoMensajeCorreo result;
        try
        {
            EmailQueueMessageV1? message;
            try { message = JsonSerializer.Deserialize<EmailQueueMessageV1>(args.Message.Body.ToString()); }
            catch (JsonException) { message = null; }
            if (message is null || message.MessageId != args.Message.MessageId || message.CorrelationId != args.Message.CorrelationId)
                result = new(false, true, "invalid_payload");
            else
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var handler = scope.ServiceProvider.GetRequiredService<IProcesadorMensajeCorreo>();
                result = await handler.ProcesarAsync(message, args.Message.DeliveryCount, alias, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            Logger.LogWarning("Email worker stage=processing errorCode=EMAIL_PROCESSING_FAILED");
            result = new(false, false, "consumer_failed");
        }
        // Bound contention/read failures. Never override a failed required state write with a terminal settlement.
        if (!result.Confirmar && !result.EnviarDlq && args.Message.DeliveryCount >= options.EffectiveMaxDeliveries
            && result.Codigo is "outbox_in_flight" or "outbox_claim_lost" or "outbox_not_found" or "outbox_read_failed")
            result = new(false, true, "delivery_budget_exhausted");
        activity?.SetTag("email.outcome", result.Codigo);
        var tags = new TagList { { "outcome", result.Confirmar ? "complete" : result.EnviarDlq ? "deadletter" : "retry" } };
        Outcomes.Add(1, tags);
        Duration.Record(Stopwatch.GetElapsedTime(started).TotalMilliseconds, tags);
        Logger.LogInformation("Email worker stage=settlement outcome={Outcome} durationMs={DurationMs}",
            result.Confirmar ? "complete" : result.EnviarDlq ? "deadletter" : "retry", Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        // Settlement stays outside processing catch. A failed settlement is never followed by another one.
        if (result.Confirmar) await args.CompleteMessageAsync(args.Message, ct);
        else if (result.EnviarDlq)
            await args.DeadLetterMessageAsync(args.Message, result.Codigo, "Mensaje pendiente de revision o fallo definitivo.", ct);
        else
        {
            if (options.RetryDelaySeconds is > 0)
                await Task.Delay(TimeSpan.FromSeconds(options.RetryDelaySeconds.Value), ct);
            await args.AbandonMessageAsync(args.Message, cancellationToken: ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { await processor.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(options.ShutdownTimeoutSeconds)); }
        finally { await client.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(options.ShutdownTimeoutSeconds)); }
    }
}
