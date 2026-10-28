using System.Text.Json;
using Azure.Messaging.ServiceBus;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.Email.Queue;

namespace MiApp.Services.Service.Email.Queue;

public sealed class AzureServiceBusEmailConsumer : ConsumidorMensajesBase, IAsyncDisposable
{
    private readonly ServiceBusClient client;
    private readonly ServiceBusProcessor processor;
    private readonly IProcesadorMensajeCorreo handler;
    private readonly EmailQueueOptions options;
    private readonly string alias;

    public AzureServiceBusEmailConsumer(IOptions<EmailQueueOptions> options, IProcesadorMensajeCorreo handler,
        ILogger<AzureServiceBusEmailConsumer> logger, IOptions<MiApp.Services.Service.Email.EmailDispatchOptions> dispatchOptions) : base(logger)
    {
        this.options = options.Value;
        if (!this.options.UseAzureServiceBus || !this.options.IsValid())
            throw new InvalidOperationException("La configuracion de Azure Service Bus no es valida.");
        this.handler = handler;
        alias = (dispatchOptions.Value.DefaultDbAlias?.Trim() ?? "");
        if (string.IsNullOrWhiteSpace(alias)) throw new InvalidOperationException("El alias del despacho es obligatorio.");
        client = new ServiceBusClient(this.options.ConnectionString!);
        processor = client.CreateProcessor(this.options.QueueName, new ServiceBusProcessorOptions {
            AutoCompleteMessages = false, PrefetchCount = 0, MaxConcurrentCalls = this.options.PrefetchCount });
        processor.ProcessMessageAsync += ProcessMessageAsync;
        processor.ProcessErrorAsync += error => {
            Logger.LogWarning("Email broker processing failed. Source {ErrorSource}", error.ErrorSource);
            return Task.CompletedTask;
        };
    }

    public override async Task ConsumirAsync(CancellationToken ct)
    {
        await processor.StartProcessingAsync(ct);
        try { await Task.Delay(Timeout.Infinite, ct); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally { await processor.StopProcessingAsync(CancellationToken.None); }
    }

    private async Task ProcessMessageAsync(ProcessMessageEventArgs args)
    {
        ResultadoMensajeCorreo result;
        try
        {
            EmailQueueMessageV1? message;
            try { message = JsonSerializer.Deserialize<EmailQueueMessageV1>(args.Message.Body.ToString()); }
            catch (JsonException) { message = null; }
            if (message is null || message.MessageId != args.Message.MessageId || message.CorrelationId != args.Message.CorrelationId)
                result = new(false, true, "invalid_payload");
            else
                result = await handler.ProcesarAsync(message, args.Message.DeliveryCount, alias, args.CancellationToken);
        }
        catch (OperationCanceledException) when (args.CancellationToken.IsCancellationRequested) { throw; }
        catch (Exception)
        {
            Logger.LogWarning("Email message processing failed. MessageId {MessageId}", args.Message.MessageId);
            result = new(false, false, "consumer_failed");
        }
        // Settlement is deliberately outside the processing catch: do not settle a second time after ACK failure.
        if (result.Confirmar) await args.CompleteMessageAsync(args.Message, args.CancellationToken);
        else if (result.EnviarDlq)
            await args.DeadLetterMessageAsync(args.Message, result.Codigo, "Mensaje pendiente de revision o fallo definitivo.", args.CancellationToken);
        else
        {
            if (options.RetryDelaySeconds is > 0)
                await Task.Delay(TimeSpan.FromSeconds(options.RetryDelaySeconds.Value), args.CancellationToken);
            await args.AbandonMessageAsync(args.Message, cancellationToken: args.CancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        await processor.DisposeAsync();
        await client.DisposeAsync();
    }
}
