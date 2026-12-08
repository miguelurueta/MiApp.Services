using System.Globalization;
using System.Security.Claims;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Resuelve únicamente ámbitos acreditados del servidor sin aceptar actor o conexión del cliente.</summary>
public interface IRbacAdministracionContextoResolver
{
    /// <summary>Contrasta identidad de Gestión, empresa, módulo y alias del principal autenticado.</summary>
    /// <param name="principal">Principal ya validado por autenticación.</param>
    /// <returns>Ámbito canónico o fallo controlado 401/403/503.</returns>
    RbacAdministracionContexto ResolverContextoAcreditadoAdministracionRbac(ClaimsPrincipal principal);
}

/// <summary>Acredita el contexto mediante configuración explícita y catálogo real de conexiones.</summary>
/// <param name="opciones">Ámbitos verificados y configurados por el servidor.</param>
/// <param name="conexiones">Catálogo existente de alias; no abre una conexión al resolver identidad.</param>
public sealed class RbacAdministracionContextoResolver(IOptions<RbacAdministracionOpciones> opciones,
    IDbConnectionFactory conexiones) : IRbacAdministracionContextoResolver
{
    /// <summary>Rechaza identidades contradictorias, recovery tokens y ámbitos no acreditados; no usa alias por defecto.</summary>
    /// <param name="principal">Principal autenticado cuya identidad no procede del body o la ruta.</param>
    /// <returns>Contexto de Gestión canónico; no contiene secretos.</returns>
    public RbacAdministracionContexto ResolverContextoAcreditadoAdministracionRbac(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true)
            throw new RbacAdministracionException("RBAC_NO_AUTENTICADO", "identidad", "resolver_contexto");
        var usuario = ObtenerClaimUnicoIdentidadRbac(principal, "usuarioid");
        var uid = ObtenerClaimUnicoIdentidadRbac(principal, "uid");
        var empresa = ObtenerClaimUnicoIdentidadRbac(principal, "emp");
        var modulo = ObtenerClaimUnicoIdentidadRbac(principal, "mod");
        var nombre = ObtenerClaimUnicoIdentidadRbac(principal, "modName");
        var alias = ObtenerClaimUnicoIdentidadRbac(principal, "defaulalias");
        if (!uint.TryParse(usuario, NumberStyles.None, CultureInfo.InvariantCulture, out var actorId) || actorId == 0
            || !uint.TryParse(uid, NumberStyles.None, CultureInfo.InvariantCulture, out var uidId) || uidId != actorId
            || !int.TryParse(empresa, NumberStyles.None, CultureInfo.InvariantCulture, out var empresaId) || empresaId <= 0
            || !int.TryParse(modulo, NumberStyles.None, CultureInfo.InvariantCulture, out var moduloId) || moduloId <= 0
            || string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(nombre)
            || principal.HasClaim(c => c.Type == "pur"))
            throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA", "identidad", "resolver_contexto");
        var ambitos = opciones.Value.Ambitos;
        if (ambitos.Count == 0)
            throw new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE", "ambito", "resolver_contexto");
        var candidatos = ambitos.Where(a => a.EmpresaId == empresaId && a.ModuloId == moduloId
            && string.Equals(a.ModuloNombre, nombre, StringComparison.Ordinal)
            && string.Equals(a.Alias, alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (candidatos.Length != 1)
            throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA", "ambito", "resolver_contexto");
        var ambito = candidatos[0];
        if (!ambito.AislamientoVerificado || string.IsNullOrWhiteSpace(ambito.Alias)
            || !conexiones.GetAvailableAliases().Contains(ambito.Alias, StringComparer.OrdinalIgnoreCase))
            throw new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE", "ambito", "resolver_contexto");
        // Un alias físico compartido por empresas/módulos contradice la declaración de aislamiento.
        if (ambitos.Count(a => string.Equals(a.Alias, ambito.Alias, StringComparison.OrdinalIgnoreCase)) != 1)
            throw new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE", "ambito", "resolver_contexto");
        return new(actorId, empresaId, moduloId, ambito.Alias);
    }

    /// <summary>Exige un único claim para impedir que valores duplicados elijan ámbitos distintos según el consumidor.</summary>
    /// <param name="principal">Principal validado.</param>
    /// <param name="tipo">Tipo fijo seleccionado por código.</param>
    /// <returns>Valor único sin normalización silenciosa o null si falta/es ambiguo.</returns>
    private static string? ObtenerClaimUnicoIdentidadRbac(ClaimsPrincipal principal, string tipo)
    {
        var claims = principal.FindAll(tipo).ToArray();
        return claims.Length == 1 ? claims[0].Value : null;
    }
}

/// <summary>Capacidades reservadas; ninguna API de negocio puede concederlas como permiso objetivo.</summary>
public static class RbacCapacidades
{
    public const string Consultar = "ADM_RBAC_CONSULTAR";
    public const string AuditoriaConsultar = "ADM_RBAC_AUDITORIA_CONSULTAR";
    public static IReadOnlyList<string> Todas { get; } = Array.AsReadOnly(new[] {
        Consultar, AuditoriaConsultar, "ADM_RBAC_USUARIO_ASIGNAR", "ADM_RBAC_USUARIO_REVOCAR",
        "ADM_RBAC_ASIGNAR", "ADM_RBAC_REVOCAR", "ADM_RBAC_PERFIL_CREAR", "ADM_RBAC_PERFIL_EDITAR", "ADM_RBAC_PERFIL_ESTADO" });
}
