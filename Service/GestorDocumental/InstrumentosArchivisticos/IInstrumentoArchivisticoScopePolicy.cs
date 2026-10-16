using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public sealed record InstrumentoArchivisticoScope(
    bool EsGlobal,
    int? IdOrganigrama,
    string ScopeEfectivo,
    IReadOnlyList<int>? AuthorizedAreaIds = null);

public sealed record InitialExpedienteContext(int? IdOrganigrama, int? IdArea);

public interface IInstrumentoArchivisticoScopePolicy
{
    Task<InstrumentoArchivisticoScope> ResolveAsync(string alias);
}

public interface IInitialExpedienteContextResolver
{
    Task<InitialExpedienteContext> ResolveAsync(string alias);
}

public sealed class InstrumentoArchivisticoScopePolicy(
    ICurrentUserService currentUser,
    IInstrumentoArchivisticoRepository repository) : IInstrumentoArchivisticoScopePolicy
{
    public async Task<InstrumentoArchivisticoScope> ResolveAsync(string alias)
    {
        if (currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION))
            return new(true, null, "GLOBAL");

        var userId = currentUser.ResolveUsuarioIdOrThrow();
        var primary = await repository.GetUserPrimaryAreaAsync(userId, alias);
        if (!IsValid(primary)) throw new UnauthorizedAccessException("INSTRUMENTO_SCOPE_UNRESOLVED");

        var areas = await repository.GetAuthorizedAreaIdsAsync(userId, primary!.IdOrganigrama, alias);
        if (!areas.Contains(primary.IdArea))
            throw new UnauthorizedAccessException("INSTRUMENTO_SCOPE_UNRESOLVED");

        return new(false, primary.IdOrganigrama, "AREAS_AUTORIZADAS", areas);
    }

    private static bool IsValid(UserPrimaryAreaRow? row) =>
        row is { IdArea: > 0, IdOrganigrama: > 0, EstadoArea: 1, EstadoPublicoArea: 1 };
}

public sealed class InitialExpedienteContextResolver(
    ICurrentUserService currentUser,
    IInstrumentoArchivisticoRepository repository,
    IInstrumentoArchivisticoScopePolicy scopePolicy) : IInitialExpedienteContextResolver
{
    public async Task<InitialExpedienteContext> ResolveAsync(string alias)
    {
        var userId = currentUser.ResolveUsuarioIdOrThrow();
        var primary = await repository.GetUserPrimaryAreaAsync(userId, alias);
        if (primary is { IdArea: > 0, IdOrganigrama: > 0, EstadoArea: 1, EstadoPublicoArea: 1 })
        {
            var scope = await scopePolicy.ResolveAsync(alias);
            if (scope.EsGlobal || (scope.IdOrganigrama == primary.IdOrganigrama
                && scope.AuthorizedAreaIds?.Contains(primary.IdArea) == true))
                return new(primary.IdOrganigrama, primary.IdArea);
        }

        var activeOrganigramas = await repository.ListActiveOrganigramaIdsAsync(alias);
        return activeOrganigramas.Count == 1
            ? new InitialExpedienteContext(activeOrganigramas[0], null)
            : new InitialExpedienteContext(null, null);
    }
}
