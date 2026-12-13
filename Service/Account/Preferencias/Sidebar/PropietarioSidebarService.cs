using System.Globalization;
using System.Security.Claims;
using MiApp.Models.Models.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;

namespace MiApp.Services.Service.Account.Preferencias.Sidebar;

/// <summary>Propietario y destino acreditados; este objeto nunca forma parte del DTO público.</summary>
public sealed class PropietarioSidebar
{
    public uint UsuarioGestionId { get; init; }
    public int EmpresaId { get; init; }
    public required string AliasGestion { get; init; }
}

/// <summary>Acredita el ámbito firmado contra el catálogo y el vínculo directo vigente.</summary>
public interface IPropietarioSidebarService
{
    /// <summary>Resuelve la cuenta canónica sin confiar en ids de otros módulos ni aceptar selectores del cliente.</summary>
    /// <param name="principal">Principal autenticado por el mecanismo JWT existente.</param>
    /// <param name="cancelacion">Cancelación propagada a las consultas mínimas.</param>
    /// <returns>Propietario autorizado o null por contexto no acreditable; los fallos técnicos se propagan.</returns>
    Task<PropietarioSidebar?> ResolverPropietarioSidebarAsync(ClaimsPrincipal principal, CancellationToken cancelacion);
}

/// <summary>Valida claims completos antes de consultar fuentes y preserva la referencia directa acreditada.</summary>
public sealed class PropietarioSidebarService : IPropietarioSidebarService
{
    private readonly IIdentidadSidebarRepository _identidades;
    private readonly IDbConnectionFactory _conexiones;

    /// <summary>Recibe proyecciones existentes de datos y el catálogo actual de alias autorizados.</summary>
    /// <param name="identidades">Lector de catálogo y vínculos directos sin credenciales.</param>
    /// <param name="conexiones">Fábrica actual para contrastar alias sin abrir conexiones alternativas.</param>
    public PropietarioSidebarService(IIdentidadSidebarRepository identidades, IDbConnectionFactory conexiones)
    {
        _identidades = identidades; _conexiones = conexiones;
    }

    /// <summary>Comprueba unicidad, empresa, módulo, alias, origen y vigencia del propietario.</summary>
    /// <param name="principal">Principal firmado; se inspeccionan todas las ocurrencias en lugar de FindFirst.</param>
    /// <param name="cancelacion">Cancelación propagada.</param>
    /// <returns>Identidad canónica y alias de Gestión o null por denegación funcional.</returns>
    public async Task<PropietarioSidebar?> ResolverPropietarioSidebarAsync(ClaimsPrincipal principal, CancellationToken cancelacion)
    {
        if (principal.Identity?.IsAuthenticated != true || principal.HasClaim(c => c.Type == "pur")) return null;
        var uid = ObtenerClaimUnicoSidebar(principal, "uid");
        var empresa = ObtenerClaimUnicoSidebar(principal, "emp");
        var modulo = ObtenerClaimUnicoSidebar(principal, "mod");
        var alias = ObtenerClaimUnicoSidebar(principal, "defaulalias");
        if (!uint.TryParse(uid, NumberStyles.None, CultureInfo.InvariantCulture, out var usuarioId) || usuarioId == 0
            || !int.TryParse(empresa, NumberStyles.None, CultureInfo.InvariantCulture, out var empresaId) || empresaId <= 0
            || !int.TryParse(modulo, NumberStyles.None, CultureInfo.InvariantCulture, out var moduloId) || moduloId <= 0
            || string.IsNullOrWhiteSpace(alias)) return null;
        if (principal.HasClaim(c => c.Type == "usuarioid")
            && (!uint.TryParse(ObtenerClaimUnicoSidebar(principal, "usuarioid"), NumberStyles.None, CultureInfo.InvariantCulture, out var redundante)
                || redundante != usuarioId)) return null;
        var subEsperado = $"{empresaId}:{moduloId}:{usuarioId}";
        if (principal.HasClaim(c => c.Type == "sub") && ObtenerClaimUnicoSidebar(principal, "sub") != subEsperado) return null;
        // JwtBearer puede mapear sub a NameIdentifier además del NameIdentifier numérico emitido.
        var identificadores = principal.FindAll(ClaimTypes.NameIdentifier).Select(c => c.Value).ToArray();
        if (identificadores.Distinct(StringComparer.Ordinal).Count() != identificadores.Length
            || identificadores.Any(v => v != subEsperado && v != usuarioId.ToString(CultureInfo.InvariantCulture))) return null;

        var modulos = await _identidades.ConsultarModulosSidebarAsync(empresaId, cancelacion);
        var candidatos = modulos.Where(m => m.ModuloId == moduloId).Take(2).ToArray();
        var gestores = modulos.Where(m => m.TipoModulo == "GESTOR DOCUMENTAL" && m.EstadoModulo == 1 && m.EstadoEmpresa == 1).Take(2).ToArray();
        if (candidatos.Length != 1 || gestores.Length != 1) return null;
        var actual = candidatos[0];
        var gestor = gestores[0];
        if (actual.EmpresaId != empresaId || gestor.EmpresaId != empresaId || actual.EstadoModulo != 1 || actual.EstadoEmpresa != 1
            || !string.Equals(actual.Alias, alias, StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(gestor.Alias)) return null;
        var aliases = _conexiones.GetAvailableAliases().ToArray();
        if (!aliases.Contains(actual.Alias, StringComparer.OrdinalIgnoreCase) || !aliases.Contains(gestor.Alias, StringComparer.OrdinalIgnoreCase)) return null;
        var origen = actual.TipoModulo switch
        {
            "GESTOR DOCUMENTAL" => (OrigenUsuarioSidebar?)OrigenUsuarioSidebar.Gestion,
            "WORKFLOW DOCUMENTAL" => OrigenUsuarioSidebar.Workflow,
            "DOCUARCHI CONTENEDOR" => OrigenUsuarioSidebar.DocuArchi,
            "RADICACION" => OrigenUsuarioSidebar.Radicacion,
            _ => null
        };
        if (origen is null) return null;
        var fuente = await _identidades.ConsultarIdentidadSidebarAsync(origen.Value, usuarioId, actual.Alias, cancelacion);
        if (fuente is null || !fuente.AccesoVigente || fuente.UsuarioGestionId == 0
            || (fuente.EmpresaId.HasValue && fuente.EmpresaId != empresaId)) return null;
        var propietario = origen == OrigenUsuarioSidebar.Gestion && string.Equals(actual.Alias, gestor.Alias, StringComparison.OrdinalIgnoreCase)
            ? fuente : await _identidades.ConsultarIdentidadSidebarAsync(OrigenUsuarioSidebar.Gestion, fuente.UsuarioGestionId, gestor.Alias, cancelacion);
        if (propietario is null || !propietario.AccesoVigente || propietario.EmpresaId != empresaId
            || propietario.UsuarioGestionId != fuente.UsuarioGestionId) return null;
        return new() { UsuarioGestionId = propietario.UsuarioGestionId, EmpresaId = empresaId, AliasGestion = gestor.Alias };
    }

    /// <summary>Exige una sola ocurrencia literal del claim, rechazando también duplicados iguales.</summary>
    /// <param name="principal">Principal autenticado del recorrido actual.</param>
    /// <param name="nombre">Nombre interno de claim que exige el contrato del emisor.</param>
    /// <returns>Valor único o null por omisión, duplicidad o valor vacío.</returns>
    private static string? ObtenerClaimUnicoSidebar(ClaimsPrincipal principal, string nombre)
    {
        var valores = principal.FindAll(nombre).Take(2).ToArray();
        return valores.Length == 1 && !string.IsNullOrWhiteSpace(valores[0].Value) ? valores[0].Value : null;
    }
}
