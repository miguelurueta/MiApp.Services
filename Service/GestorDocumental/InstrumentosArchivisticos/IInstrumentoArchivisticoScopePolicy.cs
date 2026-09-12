using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
public sealed record InstrumentoArchivisticoScope(bool EsGlobal, int? IdOrganigrama, string ScopeEfectivo, IReadOnlyList<int>? AuthorizedAreaIds = null);
public interface IInstrumentoArchivisticoScopePolicy { Task<InstrumentoArchivisticoScope> ResolveAsync(string alias); }
public sealed class InstrumentoArchivisticoScopePolicy : IInstrumentoArchivisticoScopePolicy
{
    private readonly ICurrentUserService _currentUser;
    private readonly MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos.IInstrumentoArchivisticoRepository _repository;
    public InstrumentoArchivisticoScopePolicy(ICurrentUserService currentUser, MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos.IInstrumentoArchivisticoRepository repository) { _currentUser = currentUser; _repository = repository; }
    public async Task<InstrumentoArchivisticoScope> ResolveAsync(string alias)
    {
        if (_currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION)) return new(true, null, "GLOBAL");
        var active = await _repository.GetActiveOrganigramaAsync(alias);
        if (active is not > 0) throw new UnauthorizedAccessException("INSTRUMENTO_SCOPE_UNRESOLVED");
        var areas = await _repository.GetAuthorizedAreaIdsAsync(_currentUser.ResolveUsuarioIdOrThrow(), active.Value, alias);
        return areas.Count > 0
            ? new(false, active, "AREAS_AUTORIZADAS", areas)
            : throw new UnauthorizedAccessException("INSTRUMENTO_SCOPE_UNRESOLVED");
    }
}
