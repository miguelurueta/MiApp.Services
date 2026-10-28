namespace MiApp.Services.Service.Email;

public sealed class EmailDispatchOptions
{
    public string DefaultDbAlias { get; set; } = "DA";
    // Legacy configuration only; dispatch resolves its sender from the company table.
    public string FromEmail { get; set; } = "sistema@test.local";
    public int MaxRecipients { get; set; } = 100;
    public int MaxCcRecipients { get; set; } = 50;
    public int MaxBccRecipients { get; set; } = 50;
    public int MaxSubjectLength { get; set; } = 500;
    public int MaxHtmlBodyLength { get; set; } = 500000;
    public int MaxTextBodyLength { get; set; } = 500000;
    public bool GenerateCorrelationIdIfMissing { get; set; } = true;
    // Legacy compatibility flag; invalid recipient formats are always rejected as a whole request.
    public bool EnablePartialSuccess { get; set; } = false;
    // Optional extension point. Disabled by default because it requires a provider or directory implementation.
    public bool EnableRecipientExistenceValidation { get; set; } = false;
    // Strict mode compares presentation as well as delivery content; both modes reject changed delivery content.
    public bool EnableStrictIdempotency { get; set; } = true;

    public bool IsValid() => !string.IsNullOrWhiteSpace(DefaultDbAlias) && DefaultDbAlias.Length <= 120
        && MaxRecipients > 0 && MaxCcRecipients >= 0 && MaxBccRecipients >= 0
        && MaxSubjectLength is > 0 and <= 500 && MaxHtmlBodyLength > 0 && MaxTextBodyLength > 0;
}
