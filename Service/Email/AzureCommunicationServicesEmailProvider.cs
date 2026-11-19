using System.Diagnostics;
using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.Email;
using MiApp.Services.Service.Email.Attachments;
using MiApp.Services.Service.Email.Providers.Azure;
using MiApp.Services.Service.Email.Queue;

namespace MiApp.Services.Service.Email;

/// <summary>Envia instantaneas autorizadas a ACS sin controlar estados, broker ni reintentos del Worker.</summary>
public sealed class AzureCommunicationServicesEmailProvider : IEmailProvider, IEmailAttachmentProvider
{
    private static readonly ActivitySource ActivitySource = new("MiApp.Email.Azure");
    private readonly EmailAcsOptions options;
    private readonly ILogger<AzureCommunicationServicesEmailProvider> logger;
    private readonly EmailClient? clientOverride;
    private readonly IAzureCommunicationEmailMapper mapper;
    public string ProviderCode => "AZURE_ACS";

    /// <summary>Conserva el constructor publicado para consumidores que inyectan opcionalmente un cliente SDK.</summary>
    /// <param name="options">Credenciales y limites locales del proveedor.</param>
    /// <param name="logger">Destino de diagnosticos controlados, sin excepciones ni contenido crudos.</param>
    /// <param name="client">Cliente opcional para pruebas o composicion compatible; no evita validar opciones.</param>
    public AzureCommunicationServicesEmailProvider(IOptions<EmailAcsOptions> options,
        ILogger<AzureCommunicationServicesEmailProvider> logger, EmailClient? client = null)
        : this(options, logger, client, null) { }

    /// <summary>Permite inyectar el mapper sin retirar el constructor original ni capturar contexto HTTP.</summary>
    /// <param name="options">Opciones del adaptador vinculadas a EmailDispatch:AzureAcs.</param>
    /// <param name="logger">Registro estructurado con valores controlados.</param>
    /// <param name="client">Cliente SDK opcional; la ausencia crea un cliente sin retries de transporte.</param>
    /// <param name="mapper">Mapper testeable; la ausencia utiliza la implementacion compatible del modulo.</param>
    public AzureCommunicationServicesEmailProvider(IOptions<EmailAcsOptions> options,
        ILogger<AzureCommunicationServicesEmailProvider> logger, EmailClient? client = null,
        IAzureCommunicationEmailMapper? mapper = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(logger);
        this.options = options.Value;
        this.logger = logger;
        clientOverride = client;
        this.mapper = mapper ?? new AzureCommunicationEmailMapper();
    }

    /// <summary>Conserva IEmailProvider.SendAsync para correo sin adjuntos y rechaza la perdida silenciosa de archivos.</summary>
    /// <param name="outbox">Instantanea persistida y autorizada del correo.</param>
    /// <param name="ct">Cancelacion del llamador, propagada al presupuesto de envio.</param>
    /// <returns>Aceptacion con identificador de operacion o rechazo local permanente; las excepciones remotas se propagan.</returns>
    public async Task<EmailProviderResult> SendAsync(RaEmailOutbox outbox, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(outbox);
        ct.ThrowIfCancellationRequested();
        if (outbox.CantidadAdjuntos != 0 || outbox.HashManifiestoAdjuntos is not null)
            return new(false, ErrorCode: "EMAIL_ATTACHMENT_REQUIRED") { PermanentFailure = true };
        return await EnviarCorreoPreparadoAsync(outbox, [], ct).ConfigureAwait(false);
    }

    /// <summary>Conserva el contrato de adjuntos y envia todas las copias verificadas recibidas del Worker.</summary>
    /// <param name="outbox">Instantanea cuyo conteo de adjuntos debe coincidir con las copias recibidas.</param>
    /// <param name="attachments">Copias autorizadas con nombres seguros; no se sustituyen por enlaces.</param>
    /// <param name="ct">Cancelacion solicitada por el llamador.</param>
    /// <returns>Resultado del envio o rechazo local permanente ante conteo o nombre invalido.</returns>
    public Task<EmailProviderResult> SendWithAttachmentsAsync(RaEmailOutbox outbox,
        IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(outbox);
        ArgumentNullException.ThrowIfNull(attachments);
        ct.ThrowIfCancellationRequested();
        if (attachments.Count == 0 || attachments.Count != outbox.CantidadAdjuntos
            || attachments.Any(a => !EmailAttachmentManifest.SafeName(a.FileName)))
            return Task.FromResult(new EmailProviderResult(false, ErrorCode: "EMAIL_ATTACHMENT_INVALID") { PermanentFailure = true });
        return EnviarCorreoPreparadoAsync(outbox, attachments, ct);
    }

    /// <summary>Valida y envia una sola vez; conserva la excepcion remota para que el Worker gestione la incertidumbre.</summary>
    /// <param name="outbox">Datos persistidos del mensaje, proveedor y remitente autorizado.</param>
    /// <param name="attachments">Copias verificadas que se incorporan al mensaje ACS.</param>
    /// <param name="ct">Cancelacion original, vinculada al timeout local sin sustituirla.</param>
    /// <returns>Aceptacion de operacion o fallo local comprobado; no acredita entrega al destinatario.</returns>
    private async Task<EmailProviderResult> EnviarCorreoPreparadoAsync(RaEmailOutbox outbox,
        IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        using var fallback = Activity.Current is null
            ? new Activity("AzureEmailProvider.Send").SetIdFormat(ActivityIdFormat.W3C).Start() : null;
        using var activity = ActivitySource.StartActivity("AzureEmailProvider.Send", ActivityKind.Client);
        var started = Stopwatch.GetTimestamp();
        var errorCode = "";
        string? operationId = null;
        string? messageId = null;
        string? correlationId = null;
        EmailProviderResult RechazarAntesDelEnvio(string code)
        {
            errorCode = code;
            return new(false, ErrorCode: code, ErrorMessage: "No fue posible preparar el correo para ACS.") { PermanentFailure = true };
        }
        try
        {
            ct.ThrowIfCancellationRequested();
            if (!options.IsValid()) return RechazarAntesDelEnvio("EMAIL_PROVIDER_CONFIGURATION_MISSING");
            if (!options.ValidarLimitesLocales()) return RechazarAntesDelEnvio("EMAIL_PROVIDER_CONFIGURATION_INVALID");
            if (!mapper.IntentarPrepararMensaje(outbox, attachments, options, out var message, out var mappingError))
                return RechazarAntesDelEnvio(mappingError ?? "EMAIL_PROVIDER_CONTENT_INVALID");
            messageId = outbox.MessageId;
            correlationId = outbox.CorrelationId;
            activity?.SetTag("provider", ProviderCode);
            activity?.SetTag("email.message_id", outbox.MessageId);
            activity?.SetTag("email.correlation_id", outbox.CorrelationId);
            if (outbox.CodigoProceso is { Length: > 0 and <= 80 } process && !process.Any(char.IsControl))
                activity?.SetTag("email.codigo_proceso", process);
            if (outbox.NumeroRadicado is { Length: > 0 and <= 80 } number && !number.Any(char.IsControl))
                activity?.SetTag("email.numero_radicado", number);
            EmailClient client;
            try { client = clientOverride ?? CrearClienteSinReintentos(options); }
            catch (Exception error) when (error is ArgumentException or FormatException)
            { return RechazarAntesDelEnvio("EMAIL_PROVIDER_CONFIGURATION_INVALID"); }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(options.TimeoutSeconds));
            var operation = await client.SendAsync(WaitUntil.Started, message!, timeout.Token).ConfigureAwait(false);
            var returnedId = operation.Id;
            if (string.IsNullOrWhiteSpace(returnedId) || returnedId.Length > 150 || returnedId.Any(char.IsControl))
                throw new InvalidOperationException("EMAIL_PROVIDER_OPERATION_ID_INVALID");
            operationId = returnedId;
            activity?.SetTag("email.provider_message_id", operationId);
            return new(true, operationId);
        }
        catch (Exception error)
        {
            errorCode = error is OperationCanceledException
                ? ct.IsCancellationRequested ? "EMAIL_PROVIDER_CANCELLED" : "EMAIL_PROVIDER_TIMEOUT"
                : "EMAIL_PROVIDER_OUTCOME_UNKNOWN";
            var diagnostic = EmailProviderFailureDiagnostic.FromException(error);
            activity?.SetTag("error.type", diagnostic.ExceptionType);
            if (diagnostic.HttpStatus.HasValue) activity?.SetTag("http.response.status_code", diagnostic.HttpStatus.Value);
            throw;
        }
        finally
        {
            var status = errorCode.Length == 0 ? "OK" : "ERROR";
            activity?.SetTag("send_result", status);
            if (errorCode.Length > 0) activity?.SetStatus(ActivityStatusCode.Error, errorCode);
            int? userId = int.TryParse(outbox.CreatedBy, out var value) && value > 0 ? value : null;
            logger.LogInformation("ACS requestId={RequestId} usuarioId={UsuarioId} MessageId={MessageId} CorrelationId={CorrelationId} ProviderOperationId={ProviderOperationId} stage=provider operation=AzureEmailProvider.Send durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                Activity.Current?.TraceId.ToString(), userId, messageId, correlationId, operationId,
                Stopwatch.GetElapsedTime(started).TotalMilliseconds, errorCode, status);
        }
    }

    /// <summary>Crea el cliente ACS sin retries para preservar el control de intentos de la Outbox.</summary>
    /// <param name="options">Credenciales privadas; sus valores nunca se incorporan a diagnosticos.</param>
    /// <returns>Cliente SDK configurado con cero reintentos de transporte.</returns>
    private static EmailClient CrearClienteSinReintentos(EmailAcsOptions options)
    {
        var clientOptions = new EmailClientOptions();
        clientOptions.Retry.MaxRetries = 0;
        return !string.IsNullOrWhiteSpace(options.ConnectionString)
            ? new EmailClient(options.ConnectionString, clientOptions)
            : new EmailClient(new Uri(options.Endpoint!), new AzureKeyCredential(options.AccessKey!), clientOptions);
    }
}

public sealed class EmailAcsOptions
{
    public string? Endpoint { get; set; }
    public string? ConnectionString { get; set; }
    // Compatibility only: the sender remains the authorized persisted Outbox sender.
    public string? SenderAddress { get; set; }
    public string? AccessKey { get; set; }
    public int TimeoutSeconds { get; set; } = 30;
    public int MaxBodyLength { get; set; } = 500000;
    public int MaxSubjectLength { get; set; } = 500;

    /// <summary>Conserva el contrato de presencia de credenciales sin afirmar dominio autorizado ni conectividad ACS.</summary>
    /// <returns>Verdadero si existe cadena de conexion o el par endpoint/clave; no valida la respuesta remota.</returns>
    public bool IsValid() => !string.IsNullOrWhiteSpace(ConnectionString)
        || (!string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(AccessKey));

    /// <summary>Comprueba el presupuesto local y los limites de contenido antes de construir o enviar mensajes.</summary>
    /// <returns>Verdadero si timeout y limites son positivos y el asunto respeta el campo persistente de 500 caracteres.</returns>
    public bool ValidarLimitesLocales() => TimeoutSeconds is > 0 and <= 300 && MaxBodyLength > 0 && MaxSubjectLength is > 0 and <= 500;
}
