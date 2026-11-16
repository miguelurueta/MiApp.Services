using System.Net.Mail;
using System.Text.Json;
using Azure;
using Azure.Communication.Email;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.Email;
using MiApp.Services.Service.Email.Attachments;

namespace MiApp.Services.Service.Email;

public sealed class AzureCommunicationServicesEmailProvider : IEmailProvider, IEmailAttachmentProvider
{
    private readonly EmailAcsOptions options;
    private readonly ILogger<AzureCommunicationServicesEmailProvider> logger;
    private readonly EmailClient? clientOverride;
    public string ProviderCode => "AZURE_ACS";

    public AzureCommunicationServicesEmailProvider(IOptions<EmailAcsOptions> options,
        ILogger<AzureCommunicationServicesEmailProvider> logger, EmailClient? client = null)
    { this.options = options.Value; this.logger = logger; clientOverride = client; }

    public async Task<EmailProviderResult> SendAsync(RaEmailOutbox outbox, CancellationToken ct)
    {
        // A direct legacy call must never silently omit persisted attachments.
        if (outbox.CantidadAdjuntos != 0 || outbox.HashManifiestoAdjuntos is not null)
            return new(false, ErrorCode: "EMAIL_ATTACHMENT_REQUIRED") { PermanentFailure = true };
        return await SendCoreAsync(outbox, [], ct);
    }

    public Task<EmailProviderResult> SendWithAttachmentsAsync(RaEmailOutbox outbox,
        IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        if (attachments.Count == 0 || attachments.Count != outbox.CantidadAdjuntos
            || attachments.Any(a => !EmailAttachmentManifest.SafeName(a.FileName)))
            return Task.FromResult(new EmailProviderResult(false, ErrorCode: "EMAIL_ATTACHMENT_INVALID") { PermanentFailure = true });
        return SendCoreAsync(outbox, attachments, ct);
    }

    private async Task<EmailProviderResult> SendCoreAsync(RaEmailOutbox outbox,
        IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!options.IsValid()) return new(false, ErrorCode: "EMAIL_PROVIDER_CONFIGURATION_MISSING", ErrorMessage: "Azure ACS no esta configurado.") { PermanentFailure = true };
        if (outbox.FromEmail?.Any(char.IsControl) == true)
            return new(false, ErrorCode: "EMAIL_PROVIDER_SENDER_INVALID", ErrorMessage: "El remitente persistido no es valido.") { PermanentFailure = true };
        var sender = outbox.FromEmail?.Trim();
        if (!IsAddress(sender, 255))
            return new(false, ErrorCode: "EMAIL_PROVIDER_SENDER_INVALID", ErrorMessage: "El remitente persistido no es valido.") { PermanentFailure = true };
        if (!TryParseRecipients(outbox.ToEmails, out var to) || !TryParseRecipients(outbox.CcEmails, out var cc)
            || !TryParseRecipients(outbox.BccEmails, out var bcc))
            return new(false, ErrorCode: "EMAIL_PROVIDER_RECIPIENTS_INVALID", ErrorMessage: "Los destinatarios persistidos no son validos.") { PermanentFailure = true };
        if (to.Count == 0) return new(false, ErrorCode: "EMAIL_RECIPIENTS_EMPTY", ErrorMessage: "No hay destinatarios.") { PermanentFailure = true };
        var recipients = new EmailRecipients(to, cc, bcc);
        var content = new EmailContent(outbox.Subject) { Html = outbox.HtmlBody, PlainText = outbox.TextBody };
        var message = new EmailMessage(sender!, recipients, content);
        foreach (var attachment in attachments)
            message.Attachments.Add(new EmailAttachment(attachment.FileName, attachment.ContentType, BinaryData.FromBytes(attachment.Bytes)));
        var client = clientOverride ?? CreateClient(options);
        var operation = await client.SendAsync(WaitUntil.Started, message, ct);
        logger.LogInformation("ACS email queued. MessageId {MessageId}, ProviderOperationId {ProviderOperationId}", outbox.MessageId, operation.Id);
        return new(true, operation.Id);
    }

    private static EmailClient CreateClient(EmailAcsOptions options)
    {
        // Outbox owns send retries. A transport retry must not duplicate a possibly accepted send.
        var clientOptions = new EmailClientOptions();
        clientOptions.Retry.MaxRetries = 0;
        return !string.IsNullOrWhiteSpace(options.ConnectionString)
            ? new EmailClient(options.ConnectionString, clientOptions)
            : new EmailClient(new Uri(options.Endpoint!), new AzureKeyCredential(options.AccessKey!), clientOptions);
    }

    private static bool IsAddress(string? value, int maximumLength) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= maximumLength && !value.Any(char.IsControl)
        && MailAddress.TryCreate(value, out var parsed) && string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase);

    private static bool TryParseRecipients(string? json, out List<EmailAddress> addresses)
    {
        addresses = [];
        if (string.IsNullOrWhiteSpace(json)) return true;
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array) return false;
            foreach (var item in document.RootElement.EnumerateArray())
            {
                string? address = null;
                if (item.ValueKind == JsonValueKind.String) address = item.GetString();
                else if (item.ValueKind == JsonValueKind.Object
                    && (item.TryGetProperty("Email", out var property) || item.TryGetProperty("email", out property))
                    && property.ValueKind == JsonValueKind.String) address = property.GetString();
                if (!IsAddress(address, 320)) return false;
                addresses.Add(new EmailAddress(address!));
            }
            return true;
        }
        catch (JsonException) { return false; }
    }
}

public sealed class EmailAcsOptions
{
    public string? Endpoint { get; set; }
    public string? ConnectionString { get; set; }
    // Retained only for configuration compatibility. The sender comes from the persisted Outbox.
    public string? SenderAddress { get; set; }
    public string? AccessKey { get; set; }
    public bool IsValid() => !string.IsNullOrWhiteSpace(ConnectionString)
        || (!string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(AccessKey));
}
