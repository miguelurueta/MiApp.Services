using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiApp.DTOs.DTOs.Email.Core;
using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email;

/// <summary>Huella determinista del contenido validado; no incluye IDs generados, timestamps ni secretos en logs.</summary>
public sealed class IdempotencyKeyFactory : IIdempotencyKeyFactory
{
    public string Crear(RaEmailOutbox correo, string defaultDbAlias) => "email:v1:" + Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { Alias = defaultDbAlias, Content = Canonical(correo, true) })
            + (correo.CantidadAdjuntos == 0 ? "" : "|attachments:" + correo.CantidadAdjuntos + ":" + correo.HashManifiestoAdjuntos))));

    public bool EsEquivalente(RaEmailOutbox original, RaEmailOutbox candidato, bool strict)
        => original.CantidadAdjuntos == candidato.CantidadAdjuntos
            && original.HashManifiestoAdjuntos == candidato.HashManifiestoAdjuntos
            && Canonical(original, strict) == Canonical(candidato, strict);

    private static string Canonical(RaEmailOutbox value, bool strict) => JsonSerializer.Serialize(new
    {
        value.CodigoProceso, value.EntidadNegocio, value.IdEntidadNegocio, value.NumeroRadicado,
        value.ReferenciaFuncional, value.ProveedorEnvio, value.TipoEnvio, value.RequiereCertificado,
        From = value.FromEmail.Trim().ToLowerInvariant(), Name = strict ? value.FromName : null,
        To = Recipients(value.ToEmails, strict), Cc = Recipients(value.CcEmails, strict), Bcc = Recipients(value.BccEmails, strict),
        value.Subject, value.HtmlBody, value.TextBody
    });

    private static string[] Recipients(string? json, bool strict)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        var recipients = JsonSerializer.Deserialize<List<CorreoDestinatarioDto>>(json) ?? [];
        return recipients.Select(r => JsonSerializer.Serialize(new { Email = r.Email.Trim().ToLowerInvariant(), Name = strict ? r.Name : null }))
            .Order(StringComparer.Ordinal).ToArray();
    }
}
