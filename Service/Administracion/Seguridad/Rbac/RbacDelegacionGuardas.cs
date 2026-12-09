using MiApp.Models.Models.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Decide delegabilidad después de que el caso de uso acredite capacidad y estado vigente.</summary>
public interface IRbacDelegacionGuardas
{
    /// <summary>Impide elevar autoridad por permisos reservados o editar perfiles propios/reservados.</summary>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="perfilDelActor">Indica pertenencia vigente del actor comprobada bajo transacción.</param>
    /// <param name="permisosObjetivo">Todos los permisos que adquirirían efecto en la operación.</param>
    void ValidarDelegacionCambioPerfilRbac(string perfilCodigo, bool perfilDelActor, IReadOnlyCollection<string> permisosObjetivo);

    /// <summary>Valida asignación a tercero sin confundirla con editar el contenido de un perfil propio.</summary>
    /// <param name="actorId">Actor acreditado.</param>
    /// <param name="destinatarioId">Persona de Gestión que recibiría la relación.</param>
    /// <param name="perfilCodigo">Perfil canónico objetivo.</param>
    /// <param name="permisosObjetivo">Contenido activo completo comprobado dentro de la transacción.</param>
    void ValidarDelegacionPerfilAUsuarioRbac(uint actorId, uint destinatarioId, string perfilCodigo, IReadOnlyCollection<string> permisosObjetivo);
}

/// <summary>Aplica guardas puras; la capacidad administrativa no exige acceso documental personal al permiso de negocio.</summary>
public sealed class RbacDelegacionGuardas : IRbacDelegacionGuardas
{
    /// <summary>Rechaza modificar contenido/estado de perfiles propios o reservados y permisos no delegables.</summary>
    /// <param name="perfilCodigo">Código objetivo acreditado.</param>
    /// <param name="perfilDelActor">Pertenencia comprobada por el repositorio transaccional.</param>
    /// <param name="permisosObjetivo">Permisos cuyo efecto cambiaría.</param>
    public void ValidarDelegacionCambioPerfilRbac(string perfilCodigo, bool perfilDelActor, IReadOnlyCollection<string> permisosObjetivo)
    {
        if (perfilDelActor || string.Equals(perfilCodigo, "ADMIN_SEGURIDAD_RBAC", StringComparison.Ordinal)
            || permisosObjetivo.Any(p => !EsPermisoAdministrativoDelegable(p)))
            throw new RbacAdministracionException("RBAC_DELEGACION_NO_PERMITIDA", "delegacion", "validar_perfil");
    }

    /// <summary>Valida concesión a tercero con contenido de negocio; nunca autoriza autoasignación.</summary>
    /// <param name="actorId">Actor que administra.</param>
    /// <param name="destinatarioId">Destinatario de la asignación.</param>
    /// <param name="perfilCodigo">Perfil objetivo.</param>
    /// <param name="permisosObjetivo">Contenido activo que adquiriría efecto.</param>
    public void ValidarDelegacionPerfilAUsuarioRbac(uint actorId, uint destinatarioId, string perfilCodigo, IReadOnlyCollection<string> permisosObjetivo)
    {
        if (actorId == 0 || destinatarioId == 0 || actorId == destinatarioId)
            throw new RbacAdministracionException("RBAC_DELEGACION_NO_PERMITIDA", "delegacion", "validar_destinatario");
        ValidarDelegacionCambioPerfilRbac(perfilCodigo, false, permisosObjetivo);
    }

    /// <summary>Reconoce exclusivamente códigos administrativos canónicos de negocio, excluyendo autoridad RBAC.</summary>
    /// <param name="codigo">Código obtenido del catálogo actual.</param>
    /// <returns>True si el permiso administrativo es delegable por estas APIs.</returns>
    private static bool EsPermisoAdministrativoDelegable(string codigo) => !string.IsNullOrEmpty(codigo)
        && codigo.StartsWith("ADM_", StringComparison.Ordinal)
        && !codigo.StartsWith("ADM_RBAC_", StringComparison.Ordinal)
        && codigo.All(c => c is >= 'A' and <= 'Z' or >= '0' and <= '9' or '_');
}
