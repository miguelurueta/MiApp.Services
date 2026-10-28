namespace MiApp.Services.Service.Email;

/// <summary>Optional integration point for checking mailbox existence.</summary>
public interface IEmailRecipientExistenceValidator
{
    Task<EmailRecipientExistenceResult> ValidateAsync(
        IReadOnlyCollection<string> emailAddresses,
        CancellationToken cancellationToken);
}

public sealed record EmailRecipientExistenceResult(
    bool IsSupported,
    IReadOnlySet<string> InvalidAddresses)
{
    public static EmailRecipientExistenceResult Unsupported { get; } =
        new(false, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
}

/// <summary>Default implementation. Real validation stays opt-in until a provider or directory is configured.</summary>
public sealed class DisabledEmailRecipientExistenceValidator : IEmailRecipientExistenceValidator
{
    public Task<EmailRecipientExistenceResult> ValidateAsync(
        IReadOnlyCollection<string> emailAddresses,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(EmailRecipientExistenceResult.Unsupported);
    }
}