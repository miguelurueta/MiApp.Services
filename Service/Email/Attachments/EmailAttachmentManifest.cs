using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email.Attachments;

public static class EmailAttachmentManifest
{
    // Reference is excluded: a freshly prepared copy of the same authorized version is equivalent.
    public static string? Hash(IReadOnlyList<RaEmailOutboxAdjunto> files) => files.Count == 0 ? null :
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(
            files.OrderBy(x => x.Orden).Select(x => new { x.Orden, x.NombreArchivo, x.TipoContenido,
                x.TamanoBytes, x.HashSha256, x.RolAdjunto, x.NombreGabineteOrigen, x.IdDocumentoOrigen, x.VersionOrigen })))));

    public static void Validate(IReadOnlyList<RaEmailOutboxAdjunto> files, EmailAttachmentOptions options, RaEmailOutbox? outbox = null)
    {
        if (files.Count > options.MaxAttachments || files.Select(x => x.Orden).Distinct().Count() != files.Count)
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_INVALID", true);
        foreach (var f in files)
        {
            if (f.Orden <= 0 || !SafeName(f.NombreArchivo) || f.TamanoBytes < 0 || f.TamanoBytes > options.MaxFileBytes
                || !options.AllowedContentTypes.Contains(f.TipoContenido, StringComparer.Ordinal)
                || f.HashSha256 is null || f.HashSha256.Length != 64 || f.HashSha256.Any(c => !"0123456789abcdef".Contains(c))
                || f.RolAdjunto is not ("PRINCIPAL" or "ANEXO")
                || string.IsNullOrWhiteSpace(f.CreatedBy) || f.CreatedBy.Length > 50
                || (f.NombreGabineteOrigen is null) != (f.IdDocumentoOrigen is null)
                || (f.NombreGabineteOrigen is not null && (f.NombreGabineteOrigen.Length is < 1 or > 10 || f.IdDocumentoOrigen <= 0))
                || f.VersionOrigen?.Length > 100 || (f.VersionOrigen is not null && f.IdDocumentoOrigen is null))
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_INVALID", true);
        }
        if (outbox is not null)
        {
            long estimated = 64 * 1024L + Encoding.UTF8.GetByteCount(outbox.HtmlBody ?? "")
                + Encoding.UTF8.GetByteCount(outbox.TextBody ?? "") + Encoding.UTF8.GetByteCount(outbox.Subject)
                + Encoding.UTF8.GetByteCount(outbox.ToEmails) + Encoding.UTF8.GetByteCount(outbox.CcEmails ?? "")
                + Encoding.UTF8.GetByteCount(outbox.BccEmails ?? "");
            foreach (var f in files) estimated = checked(estimated + ((f.TamanoBytes + 2) / 3 * 4) * 105 / 100 + 4096);
            if (estimated > options.MaxEncodedMessageBytes)
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_LIMIT_EXCEEDED", true);
        }
    }

    public static bool SafeName(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 255
        && value is not ("." or "..") && !value.Any(c => char.IsControl(c) || char.IsSurrogate(c) || "<>:\"/\\|?*".Contains(c))
        && !value.EndsWith('.') && !value.EndsWith(' ');
}
