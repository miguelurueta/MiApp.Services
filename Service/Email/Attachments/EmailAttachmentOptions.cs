namespace MiApp.Services.Service.Email.Attachments;

public sealed class EmailAttachmentOptions
{
    // Enable only after migration, all consumers upgraded, shared storage and authorizer/scanner deployment.
    public bool Enabled { get; set; }
    public string StorageRoot { get; set; } = "";
    public int MaxAttachments { get; set; } = 20;
    public long MaxFileBytes { get; set; } = 5 * 1024 * 1024;
    // Conservative local policy, NOT an assertion of a provider's contractual limit.
    public long MaxEncodedMessageBytes { get; set; } = 9 * 1024 * 1024;
    public string[] AllowedContentTypes { get; set; } = ["application/pdf"];
    public bool IsValid() => !Enabled || (Path.IsPathFullyQualified(StorageRoot)
        && MaxAttachments is > 0 and <= 100 && MaxFileBytes is > 0 and <= 20 * 1024 * 1024
        && MaxEncodedMessageBytes > 0 && AllowedContentTypes.Length > 0);
}
