using MiApp.Models.Models.Email;
namespace MiApp.Services.Service.Email;

/// <summary>Adapter reservado para Certimail. No se activa hasta recibir su contrato oficial.</summary>
public sealed class CertimailEmailProvider : IEmailProvider
{
    public string ProviderCode => "CERTIMAIL";
    public Task<EmailProviderResult> SendAsync(RaEmailOutbox outbox, CancellationToken ct) =>
        Task.FromResult(new EmailProviderResult(false, ErrorCode: "CERTIMAIL_INTEGRATION_BLOCKED", ErrorMessage: "Falta documentación oficial de Certimail.") { PermanentFailure = true });
}

public sealed class EmailProviderResolver : IEmailProviderResolver
{
    private readonly IReadOnlyDictionary<string, IEmailProvider> _providers;
    public EmailProviderResolver(IEnumerable<IEmailProvider> providers) => _providers = providers.ToDictionary(x => x.ProviderCode, StringComparer.OrdinalIgnoreCase);
    public IEmailProvider Resolve(string providerCode) => _providers.TryGetValue(providerCode, out var p) ? p : throw new InvalidOperationException("EMAIL_PROVIDER_UNAVAILABLE");
}