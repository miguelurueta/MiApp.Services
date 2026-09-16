namespace MiApp.Services.Service.Email;

public sealed class EmailDispatchOptions
{
    public string FromEmail { get; set; } = "sistema@test.local";
    public int MaxRecipients { get; set; } = 100;
    public int MaxCcRecipients { get; set; } = 50;
    public int MaxBccRecipients { get; set; } = 50;
    public int MaxSubjectLength { get; set; } = 500;
    public int MaxHtmlBodyLength { get; set; } = 500000;
    public int MaxTextBodyLength { get; set; } = 500000;
    public bool GenerateCorrelationIdIfMissing { get; set; } = true;
    public bool EnablePartialSuccess { get; set; } = true;
    // Strict mode compares presentation as well as delivery content; both modes reject changed delivery content.
    public bool EnableStrictIdempotency { get; set; } = true;

    public bool IsValid() => !string.IsNullOrWhiteSpace(FromEmail) && MaxRecipients > 0 && MaxCcRecipients >= 0 && MaxBccRecipients >= 0
        && MaxSubjectLength is > 0 and <= 500 && MaxHtmlBodyLength > 0 && MaxTextBodyLength > 0;
}
