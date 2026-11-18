using MiApp.DTOs.DTOs.Email.Core;
using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email.Attachments;

// Supplied by a trusted producer, never deserialized from an HTTP request.
public sealed record EmailAttachmentContext(int CompanyId, int UserId, string DatabaseAlias,
    string ProcessCode, string BusinessEntity, string BusinessId);

public sealed record EmailAttachmentSourceRequest(string SourceId, string FileName, string ContentType,
    string Role = "ANEXO", string? Cabinet = null, long? DocumentId = null, string? Version = null);

public interface IEmailAttachmentSource
{
    // Implementations must authorize the user/company/document before opening the exact source.
    Task<Stream> OpenAuthorizedAsync(EmailAttachmentSourceRequest request, EmailAttachmentContext context, CancellationToken ct);
}

public sealed class DeniedEmailAttachmentSource : IEmailAttachmentSource
{
    public Task<Stream> OpenAuthorizedAsync(EmailAttachmentSourceRequest request, EmailAttachmentContext context, CancellationToken ct)
        => throw new EmailAttachmentException("EMAIL_ATTACHMENT_SOURCE_UNAVAILABLE", true);
}

public interface IEmailAttachmentScanner
{
    // Must inspect actual content, MIME/signature and malware; false prevents preparation.
    Task<bool> IsSafeAsync(Stream content, string contentType, CancellationToken ct);
}

public sealed class DeniedEmailAttachmentScanner : IEmailAttachmentScanner
{
    public Task<bool> IsSafeAsync(Stream content, string contentType, CancellationToken ct) => Task.FromResult(false);
}

public interface IEmailAttachmentContextAccessor
{
    EmailAttachmentContext Get(SolicitudEnvioCorreoDto request, string alias, int companyId);
}

public sealed record PreparedEmailAttachment(string Reference, EmailAttachmentContext Context, RaEmailOutboxAdjunto Metadata);
public sealed record EmailAttachmentContent(string FileName, string ContentType, byte[] Bytes);

public interface IEmailAttachmentStore
{
    Task<string> PrepareAsync(EmailAttachmentSourceRequest request, EmailAttachmentContext context, CancellationToken ct);
    Task<PreparedEmailAttachment> DescribeAsync(string reference, EmailAttachmentContext context, CancellationToken ct);
    Task<EmailAttachmentContent> ReadVerifiedAsync(RaEmailOutboxAdjunto metadata, CancellationToken ct);
}

public interface IEmailAttachmentProvider
{
    Task<EmailProviderResult> SendWithAttachmentsAsync(RaEmailOutbox outbox,
        IReadOnlyList<EmailAttachmentContent> attachments, CancellationToken ct);
}

public sealed class EmailAttachmentException(string code, bool permanent) : Exception(code)
{
    public string Code { get; } = code;
    public bool Permanent { get; } = permanent;
}
