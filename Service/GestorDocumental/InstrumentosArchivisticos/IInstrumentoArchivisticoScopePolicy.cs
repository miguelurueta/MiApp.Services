using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
public sealed record InstrumentoArchivisticoScope(bool EsGlobal, int? IdOrganigrama, string ScopeEfectivo);
public interface IInstrumentoArchivisticoScopePolicy { InstrumentoArchivisticoScope Resolve(string? requestedScope = null); }
public sealed class InstrumentoArchivisticoScopePolicy : IInstrumentoArchivisticoScopePolicy
{
    private readonly ICurrentUserService _currentUser;
    public InstrumentoArchivisticoScopePolicy(ICurrentUserService currentUser) => _currentUser = currentUser;
    public InstrumentoArchivisticoScope Resolve(string? requestedScope = null)
    {
        if (_currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION)) return new(true, null, "GLOBAL");
        var raw = _currentUser.GetClaimValue("RA_ID_ORGANIGRAMA") ?? _currentUser.GetClaimValue("idOrganigrama");
        return int.TryParse(raw, out var id) && id > 0 ? new(false, id, "ORGANIGRAMA") : throw new UnauthorizedAccessException("INSTRUMENTO_SCOPE_UNRESOLVED");
    }
}
