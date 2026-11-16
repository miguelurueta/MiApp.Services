using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email;

public interface IEmailProvider
{
    string ProviderCode { get; }
    Task<EmailProviderResult> SendAsync(RaEmailOutbox outbox, CancellationToken ct);
}

public sealed record EmailProviderResult(bool Success, string? ProviderMessageId = null, string? ErrorCode = null, string? ErrorMessage = null)
{
    public bool PermanentFailure { get; init; }
}

public interface IEmailProviderResolver
{
    IEmailProvider Resolve(string providerCode);
}
