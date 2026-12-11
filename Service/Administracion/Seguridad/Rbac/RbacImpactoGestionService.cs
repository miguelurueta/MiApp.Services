using System.Security.Cryptography;
using System.Text.Json;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Calcula impacto sobre una instantánea acreditada; no consulta datos ni concede autoridad.</summary>
public interface IRbacImpactoGestionService
{
    /// <summary>Valida delegación y compara conjuntos efectivos antes/después sin depender de una página.</summary>
    /// <param name="contexto">Actor y ámbito del servidor.</param>
    /// <param name="comando">Operación y destino, sin usar la expectativa para fabricar el estado actual.</param>
    /// <param name="estado">Estado completo leído por Repository en una sola unidad.</param>
    /// <returns>Huella canónica y cantidad de personas con cambios efectivos; estados previstos independientes de la expectativa.</returns>
    RbacImpactoGestion CalcularImpactoEfectivoGestionRbac(RbacAdministracionContexto contexto, RbacComandoCompartido comando, RbacEstadoGestion estado);
}

/// <summary>Reutiliza guardas del módulo y cuenta diferencias de acceso, no miembros ni filas paginadas.</summary>
/// <param name="guardas">Reglas comunes de delegación administrativa.</param>
public sealed class RbacImpactoGestionService(IRbacDelegacionGuardas guardas) : IRbacImpactoGestionService
{
    /// <summary>Comprueba el recurso, valida guardas y simula solo la relación o estado solicitado.</summary>
    /// <param name="contexto">Identidad y ámbito acreditados.</param>
    /// <param name="comando">Intención de perfil o de usuario-perfil.</param>
    /// <param name="estado">Snapshot interno completo y coherente.</param>
    /// <returns>Resultado sin personas, cuerpos o motivos privados.</returns>
    public RbacImpactoGestion CalcularImpactoEfectivoGestionRbac(RbacAdministracionContexto contexto, RbacComandoCompartido comando, RbacEstadoGestion estado)
    {
        var perfil=estado.Perfiles.SingleOrDefault(p=>p.Codigo==comando.PerfilCodigo)
            ?? throw new RbacAdministracionException("RBAC_RECURSO_NO_ENCONTRADO","consulta","comprobar_perfil");
        var propios=estado.Membresias.Any(m=>m.UsuarioId==contexto.ActorId && m.PerfilId==perfil.Id && m.Activo);
        var permisos=estado.Concesiones.Where(c=>c.PerfilId==perfil.Id && c.Activo)
            .Join(estado.Permisos,c=>c.PermisoId,p=>p.Id,(_,p)=>p.Codigo).ToArray();
        var relacion=estado.Membresias.SingleOrDefault(m=>m.PerfilId==perfil.Id && m.UsuarioId==comando.DestinatarioId);
        if(comando.Familia=="usuario_perfil") {
            var persona=estado.Personas.SingleOrDefault(p=>p.Id==comando.DestinatarioId)
                ?? throw new RbacAdministracionException("RBAC_RECURSO_NO_ENCONTRADO","consulta","comprobar_destinatario");
            if(comando.Operacion=="asignar") {
                guardas.ValidarDelegacionPerfilAUsuarioRbac(contexto.ActorId,persona.Id,perfil.Codigo,permisos);
                if(!persona.Activo || !perfil.Activo)
                    throw new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO","estado","validar_concesion");
            } else if(comando.Operacion!="revocar")
                throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","seleccionar_operacion");
            else guardas.ValidarDelegacionCambioPerfilRbac(perfil.Codigo,false,Array.Empty<string>());
        } else if(comando.Familia=="perfil" && comando.Operacion is "editar" or "activar" or "desactivar")
            guardas.ValidarDelegacionCambioPerfilRbac(perfil.Codigo,propios,comando.Operacion=="activar" ? permisos : Array.Empty<string>());
        else throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","seleccionar_operacion");
        var anterior=comando.Familia=="usuario_perfil" ? relacion is null ? "ausente" : relacion.Activo ? "activo" : "inactivo" : perfil.Activo ? "activo" : "inactivo";
        var actual=comando.Operacion switch { "asignar" or "activar"=>"activo", "revocar"=>anterior=="ausente" ? "ausente" : "inactivo", "desactivar"=>"inactivo", _=>anterior };
        var afectados=estado.Personas.Count(p=>p.Activo && !ObtenerPermisosEfectivosPersonaRbac(p.Id,perfil.Id,comando,estado,false)
            .SetEquals(ObtenerPermisosEfectivosPersonaRbac(p.Id,perfil.Id,comando,estado,true)));
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {
            Version=1,contexto.ActorId,contexto.EmpresaId,contexto.ModuloId,contexto.Alias,comando.Familia,comando.Operacion,comando.PerfilCodigo,comando.DestinatarioId,
            Perfiles=estado.Perfiles.OrderBy(p=>p.Id).ToArray(),Personas=estado.Personas.OrderBy(p=>p.Id).ToArray(),
            Membresias=estado.Membresias.OrderBy(m=>m.UsuarioId).ThenBy(m=>m.PerfilId).ToArray(),
            Permisos=estado.Permisos.OrderBy(p=>p.Id).ToArray(),Concesiones=estado.Concesiones.OrderBy(c=>c.PerfilId).ThenBy(c=>c.PermisoId).ToArray()
        });
        return new() { Operacion=comando.Operacion,EstadoAnterior=anterior,EstadoActual=actual,
            HuellaImpacto=Convert.ToHexStringLower(SHA256.HashData(bytes)),UsuariosAfectados=afectados,RequiereNuevoLogin=afectados>0 };
    }

    /// <summary>Obtiene la unión administrativa efectiva y simula exclusivamente el cambio objetivo sin alterar el snapshot.</summary>
    /// <param name="personaId">Persona cuyo conjunto se compara.</param>
    /// <param name="perfilId">Perfil objetivo de la operación.</param>
    /// <param name="comando">Cambio a simular.</param>
    /// <param name="estado">Datos acreditados, incluidas vías alternativas.</param>
    /// <param name="simular">Indica estado posterior frente al estado actual.</param>
    /// <returns>Conjunto ordinal deduplicado de permisos administrativos activos.</returns>
    private static HashSet<string> ObtenerPermisosEfectivosPersonaRbac(uint personaId,uint perfilId,RbacComandoCompartido comando,RbacEstadoGestion estado,bool simular)
    {
        var asignaciones=estado.Membresias.Where(m=>m.UsuarioId==personaId && m.Activo).Select(m=>m.PerfilId).ToHashSet();
        if(simular && comando.Familia=="usuario_perfil" && comando.DestinatarioId==personaId) {
            if(comando.Operacion=="asignar")asignaciones.Add(perfilId);
            else if(comando.Operacion=="revocar")asignaciones.Remove(perfilId);
        }
        var perfiles=estado.Perfiles.Where(p=>asignaciones.Contains(p.Id) &&
            (simular && comando.Familia=="perfil" && p.Id==perfilId && comando.Operacion is "activar" or "desactivar" ? comando.Operacion=="activar" : p.Activo))
            .Select(p=>p.Id).ToHashSet();
        var ids=estado.Concesiones.Where(c=>c.Activo && perfiles.Contains(c.PerfilId)).Select(c=>c.PermisoId).ToHashSet();
        return estado.Permisos.Where(p=>p.Activo && ids.Contains(p.Id) && p.Codigo.StartsWith("ADM_",StringComparison.Ordinal))
            .Select(p=>p.Codigo).ToHashSet(StringComparer.Ordinal);
    }
}
