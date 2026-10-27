using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingIdentityResolver
{
    Task<StorageProcessingIdentity> ResolveAsync(string serverAlias, string cabinet, long documentId, CancellationToken cancellationToken = default);
}

public sealed class StorageProcessingIdentityResolver(
    IDbConnectionFactory connections, IStorageRouteRepository routes,
    IOptions<StorageProcessingOptions> options) : IStorageProcessingIdentityResolver
{
    public async Task<StorageProcessingIdentity> ResolveAsync(string serverAlias, string cabinet, long documentId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var alias = serverAlias?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(alias) || !connections.GetAvailableAliases().Contains(alias, StringComparer.OrdinalIgnoreCase))
            throw new StorageProcessingException("STORAGE_PROCESSING_ALIAS_UNKNOWN");
        var mappings = options.Value.BaseScopes.Where(x => string.Equals(x.Key, alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (mappings.Length != 1 || string.IsNullOrWhiteSpace(mappings[0].Value))
            throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_MISSING");
        var scope = mappings[0].Value.Normalize(NormalizationForm.FormC);
        if (scope.Length > 120 || !string.Equals(scope, scope.Trim(), StringComparison.Ordinal))
            throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_INVALID");
        if (documentId <= 0 || string.IsNullOrWhiteSpace(cabinet) || cabinet.Length > 80 || !Regex.IsMatch(cabinet, @"\A[A-Za-z0-9_]+\z"))
            throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_INVALID");
        // Routes are server metadata. No user identity, assignment or client alias grants processing eligibility.
        var found = await routes.GetRoutesAsync(cabinet, alias).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        var names = found.Select(x => x.NombreGabinete).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
        if (names.Length != 1 || names[0].Length > 80 || !Regex.IsMatch(names[0], @"\A[A-Za-z0-9_]+\z")
            || !string.Equals(names[0], cabinet, StringComparison.OrdinalIgnoreCase))
            throw new StorageProcessingException("STORAGE_PROCESSING_CABINET_UNRESOLVED");
        return new(new(alias, scope), names[0], documentId);
    }
}
