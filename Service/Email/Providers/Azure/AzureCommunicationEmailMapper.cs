using System.Net.Mail;
using System.Text.Json;
using Azure.Communication.Email;
using MiApp.Models.Models.Email;
using MiApp.Services.Service.Email.Attachments;

namespace MiApp.Services.Service.Email.Providers.Azure;

/// <summary>Prepara contenido ACS exclusivamente desde el Outbox y adjuntos previamente autorizados.</summary>
public interface IAzureCommunicationEmailMapper
{
    /// <summary>Valida el contexto persistido y construye el mensaje sin realizar operaciones de red.</summary>
    /// <param name="outbox">Instantanea confiable del despacho, con remitente seleccionado para la empresa.</param>
    /// <param name="attachments">Copias verificadas que ya autorizo el motor de adjuntos.</param>
    /// <param name="options">Limites locales de asunto y de cada cuerpo, expresados en caracteres .NET.</param>
    /// <param name="message">Mensaje preparado cuando todas las validaciones resultan satisfactorias.</param>
    /// <param name="errorCode">Codigo funcional controlado cuando no puede prepararse el mensaje.</param>
    /// <returns>Verdadero si el mensaje esta preparado; falso si se rechazo antes de enviar.</returns>
    bool IntentarPrepararMensaje(RaEmailOutbox outbox, IReadOnlyList<EmailAttachmentContent> attachments,
        EmailAcsOptions options, out EmailMessage? message, out string? errorCode);
}

/// <summary>Mapea correo normal a ACS conservando remitente, destinatarios, cuerpos y bytes de los adjuntos.</summary>
public sealed class AzureCommunicationEmailMapper : IAzureCommunicationEmailMapper
{
    /// <summary>Rechaza entradas persistidas invalidas antes de construir un mensaje ACS.</summary>
    /// <param name="outbox">Despacho persistido, sin permitir correo certificado mediante ACS.</param>
    /// <param name="attachments">Contenido verificado recibido del Worker, nunca rutas enviadas por el cliente.</param>
    /// <param name="options">Limites locales positivos y configurados del adaptador.</param>
    /// <param name="message">Mensaje valido con todos los adjuntos; nulo ante rechazo.</param>
    /// <param name="errorCode">Codigo de rechazo controlado; nulo cuando la preparacion es correcta.</param>
    /// <returns>Indica si se puede invocar el proveedor con el mensaje preparado.</returns>
    public bool IntentarPrepararMensaje(RaEmailOutbox outbox, IReadOnlyList<EmailAttachmentContent> attachments,
        EmailAcsOptions options, out EmailMessage? message, out string? errorCode)
    {
        ArgumentNullException.ThrowIfNull(outbox);
        ArgumentNullException.ThrowIfNull(attachments);
        ArgumentNullException.ThrowIfNull(options);
        message = null;
        errorCode = "EMAIL_PROVIDER_TYPE_UNSUPPORTED";
        if (!string.Equals(outbox.ProveedorEnvio, "AZURE_ACS", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(outbox.TipoEnvio, "NORMAL", StringComparison.OrdinalIgnoreCase)
            || outbox.RequiereCertificado != 0) return false;
        errorCode = "EMAIL_PROVIDER_TRACE_INVALID";
        if (!ValidarIdentificador(outbox.MessageId, 80) || !ValidarIdentificador(outbox.CorrelationId, 120)) return false;
        errorCode = "EMAIL_PROVIDER_SENDER_INVALID";
        if (outbox.FromEmail?.Any(char.IsControl) == true || !ValidarDireccion(outbox.FromEmail?.Trim(), 255)) return false;
        errorCode = "EMAIL_PROVIDER_RECIPIENTS_INVALID";
        if (!IntentarLeerDestinatarios(outbox.ToEmails, out var to)
            || !IntentarLeerDestinatarios(outbox.CcEmails, out var cc)
            || !IntentarLeerDestinatarios(outbox.BccEmails, out var bcc)) return false;
        errorCode = "EMAIL_RECIPIENTS_EMPTY";
        if (to.Count == 0) return false;
        errorCode = "EMAIL_PROVIDER_CONTENT_INVALID";
        if (string.IsNullOrWhiteSpace(outbox.Subject) || outbox.Subject.Any(char.IsControl)
            || outbox.Subject.Length > options.MaxSubjectLength
            || (string.IsNullOrWhiteSpace(outbox.HtmlBody) && string.IsNullOrWhiteSpace(outbox.TextBody))
            || outbox.HtmlBody?.Length > options.MaxBodyLength || outbox.TextBody?.Length > options.MaxBodyLength) return false;
        var recipients = new EmailRecipients(to, cc, bcc);
        var content = new EmailContent(outbox.Subject) { Html = outbox.HtmlBody, PlainText = outbox.TextBody };
        message = new EmailMessage(outbox.FromEmail.Trim(), recipients, content);
        foreach (var attachment in attachments)
            message.Attachments.Add(new EmailAttachment(attachment.FileName, attachment.ContentType, BinaryData.FromBytes(attachment.Bytes)));
        errorCode = null;
        return true;
    }

    /// <summary>Valida presencia, longitud y ausencia de controles en un identificador persistido.</summary>
    /// <param name="value">Identificador del mensaje o de correlacion.</param>
    /// <param name="maximumLength">Longitud permitida por el contrato persistente correspondiente.</param>
    /// <returns>Verdadero cuando el identificador puede conservarse como trazabilidad.</returns>
    private static bool ValidarIdentificador(string? value, int maximumLength) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= maximumLength && !value.Any(char.IsControl);

    /// <summary>Comprueba una direccion simple sin aceptar nombres de presentacion ni controles.</summary>
    /// <param name="value">Direccion completa que se pretende enviar al SDK.</param>
    /// <param name="maximumLength">Limite del campo persistente o del destinatario.</param>
    /// <returns>Verdadero cuando la direccion coincide exactamente con su interpretacion de correo.</returns>
    private static bool ValidarDireccion(string? value, int maximumLength) => !string.IsNullOrWhiteSpace(value)
        && value.Length <= maximumLength && !value.Any(char.IsControl)
        && MailAddress.TryCreate(value, out var parsed) && string.Equals(parsed.Address, value, StringComparison.OrdinalIgnoreCase);

    /// <summary>Lee los formatos JSON historicos de destinatarios sin aceptar parcialmente listas invalidas.</summary>
    /// <param name="json">Arreglo JSON de cadenas u objetos con propiedad Email o email; vacio significa sin destinatarios.</param>
    /// <param name="addresses">Lista completa valida; el llamador debe descartarla si se devuelve falso.</param>
    /// <returns>Falso si el JSON o cualquiera de sus direcciones es invalido.</returns>
    private static bool IntentarLeerDestinatarios(string? json, out List<EmailAddress> addresses)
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
                if (!ValidarDireccion(address, 320)) return false;
                addresses.Add(new EmailAddress(address!));
            }
            return true;
        }
        catch (JsonException) { return false; }
    }
}
