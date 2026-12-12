using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Casos de uso específicos para asignar/reactivar y revocar permisos de perfiles administrativos.</summary>
public interface IRbacPermisosPerfilService
{
    /// <summary>Asigna o reactiva una concesión y conserva el primer resultado de su clave idempotente.</summary>
    /// <param name="principal">Principal autenticado del servidor.</param>
    /// <param name="perfilCodigo">Código canónico del perfil destino.</param>
    /// <param name="permisoCodigo">Permiso administrativo existente y delegable.</param>
    /// <param name="solicitud">Motivo y estado esperado; no contiene actor ni ámbito.</param>
    /// <param name="clave">UUID D obligatorio del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual del servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa anterior al commit.</param>
    /// <returns>HTTP 200 con resultado confirmado/reproducido o error seguro del catálogo existente.</returns>
    Task<RbacRespuestaHttp> AsignarPermisoAPerfilRbacAsync(ClaimsPrincipal principal, string perfilCodigo,
        string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave, string requestId,
        CancellationToken cancellationToken = default);

    /// <summary>Revoca solo la relación indicada; conserva la autoría de asignación y audita también el no-op.</summary>
    /// <param name="principal">Principal autenticado del servidor.</param>
    /// <param name="perfilCodigo">Código canónico del perfil destino.</param>
    /// <param name="permisoCodigo">Permiso administrativo existente y delegable.</param>
    /// <param name="solicitud">Motivo y expectativa explícitos.</param>
    /// <param name="clave">UUID D obligatorio del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual del servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa anterior al commit.</param>
    /// <returns>HTTP 200 con transición/no-op/replay o diagnóstico público sanitizado.</returns>
    Task<RbacRespuestaHttp> RevocarPermisoDePerfilRbacAsync(ClaimsPrincipal principal, string perfilCodigo,
        string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave, string requestId,
        CancellationToken cancellationToken = default);
}

/// <summary>Valida intención, delegación y expectativa sin SQL ni nueva infraestructura de seguridad.</summary>
/// <param name="resolver">Identidad y ámbito acreditados desde el principal y la configuración del servidor.</param>
/// <param name="repository">Repositorio específico sobre la unidad compartida.</param>
/// <param name="guardas">Política vigente de perfiles propios, reservados y permisos delegables.</param>
/// <param name="mapper">Proyección cerrada de resultados durables.</param>
/// <param name="errores">Catálogo/fábrica existentes, con causa y correlación sanitizadas.</param>
public sealed class RbacPermisosPerfilService(IRbacAdministracionContextoResolver resolver,
    IRbacPermisosPerfilRepository repository, IRbacDelegacionGuardas guardas, IMapper mapper,
    IRbacErrorResponseFactory errores) : IRbacPermisosPerfilService
{
    /// <summary>Exige ADM_RBAC_ASIGNAR y deriva toda identidad/ámbito del servidor antes de asignar o reactivar.</summary>
    /// <param name="principal">Principal autenticado.</param>
    /// <param name="perfilCodigo">Perfil destino canónico.</param>
    /// <param name="permisoCodigo">Permiso destino canónico.</param>
    /// <param name="solicitud">Motivo y expectativa cerrados.</param>
    /// <param name="clave">UUID D de la intención.</param>
    /// <param name="requestId">Correlación actual del servidor.</param>
    /// <param name="cancellationToken">Cancelación de la unidad.</param>
    /// <returns>Resultado confirmado/no-op/replay o error seguro.</returns>
    public Task<RbacRespuestaHttp> AsignarPermisoAPerfilRbacAsync(ClaimsPrincipal principal, string perfilCodigo,
        string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave, string requestId,
        CancellationToken cancellationToken = default)
        => EjecutarCambioPermisoPerfilRbacAsync(principal, perfilCodigo, permisoCodigo, solicitud, clave,
            requestId, "asignar", "ADM_RBAC_ASIGNAR", cancellationToken);

    /// <summary>Exige ADM_RBAC_REVOCAR y conserva la autoría original al revocar una concesión activa.</summary>
    /// <param name="principal">Principal autenticado.</param>
    /// <param name="perfilCodigo">Perfil destino canónico.</param>
    /// <param name="permisoCodigo">Permiso destino canónico.</param>
    /// <param name="solicitud">Motivo y expectativa cerrados.</param>
    /// <param name="clave">UUID D de la intención.</param>
    /// <param name="requestId">Correlación actual del servidor.</param>
    /// <param name="cancellationToken">Cancelación de la unidad.</param>
    /// <returns>Resultado confirmado/no-op/replay o error seguro.</returns>
    public Task<RbacRespuestaHttp> RevocarPermisoDePerfilRbacAsync(ClaimsPrincipal principal, string perfilCodigo,
        string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave, string requestId,
        CancellationToken cancellationToken = default)
        => EjecutarCambioPermisoPerfilRbacAsync(principal, perfilCodigo, permisoCodigo, solicitud, clave,
            requestId, "revocar", "ADM_RBAC_REVOCAR", cancellationToken);

    /// <summary>Autoriza el claim, resuelve ámbito y devuelve el resultado durable sin reconsultar después del commit.</summary>
    /// <param name="principal">Principal validado por autenticación.</param>
    /// <param name="perfilCodigo">Código canónico de perfil.</param>
    /// <param name="permisoCodigo">Código canónico de permiso.</param>
    /// <param name="solicitud">Intención cerrada recibida por HTTP.</param>
    /// <param name="clave">GUID D; se normaliza mediante su valor Guid.</param>
    /// <param name="requestId">Correlación actual, distinta de la del evento previo cuando hay replay.</param>
    /// <param name="operacion">Asignar o revocar, fijado por el método público.</param>
    /// <param name="capacidad">Capacidad específica fijada por el método público.</param>
    /// <param name="cancellationToken">Cancelación previa a la confirmación.</param>
    /// <returns>Envelope compatible; conserva causa primaria/secundaria para la fábrica existente.</returns>
    private async Task<RbacRespuestaHttp> EjecutarCambioPermisoPerfilRbacAsync(ClaimsPrincipal principal,
        string perfilCodigo, string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave,
        string requestId, string operacion, string capacidad, CancellationToken cancellationToken)
    {
        var reloj = Stopwatch.StartNew();
        RbacAdministracionContexto? contexto = null;
        try
        {
            if (principal.Identity?.IsAuthenticated != true)
                throw new RbacAdministracionException("RBAC_NO_AUTENTICADO", "identidad", "cambiar_permiso_perfil");
            if (!principal.HasClaim("perm", capacidad))
                throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA", "autorizacion", "cambiar_permiso_perfil");
            contexto = resolver.ResolverContextoAcreditadoAdministracionRbac(principal);
            var comando = ValidarIntencionPermisoPerfilRbac(perfilCodigo, permisoCodigo, solicitud, clave, operacion);
            var confirmado = await repository.EjecutarCambioPermisoPerfilRbacAsync(contexto, comando, requestId,
                estado => DecidirTransicionPermisoPerfilRbac(comando, estado), cancellationToken).ConfigureAwait(false);
            var publico = mapper.Map<RbacResultadoPermisoPerfilDto>(confirmado.Resultado);
            publico.PerfilCodigo = comando.PerfilCodigo;
            publico.PermisoCodigo = comando.PermisoCodigo!;
            return new(200, new AppResponses<object>
            {
                success = true, message = "OK", data = publico,
                meta = new() { Status = "success", RequestId = requestId }
            });
        }
        catch (Exception causa) when (causa is not OperationCanceledException)
        {
            return errores.CrearRespuestaErrorAdministrativoRbac(causa, requestId, reloj.ElapsedMilliseconds, contexto?.ActorId);
        }
    }

    /// <summary>Valida UUID, códigos, estados y motivo normalizado representable por el destino latin1.</summary>
    /// <param name="perfilCodigo">Código exacto de 1..80 caracteres.</param>
    /// <param name="permisoCodigo">Código exacto de 1..120 caracteres.</param>
    /// <param name="solicitud">Cuerpo sin datos de actor/ámbito.</param>
    /// <param name="clave">UUID textual en formato D distinto de cero.</param>
    /// <param name="operacion">Operación fijada por el caso de uso.</param>
    /// <returns>Comando canónico con motivo Trim para huella determinista; no cambia códigos históricos.</returns>
    private static RbacComandoCompartido ValidarIntencionPermisoPerfilRbac(string perfilCodigo,
        string permisoCodigo, RbacCambioPermisoPerfilDto solicitud, string? clave, string operacion)
    {
        if (!Guid.TryParseExact(clave, "D", out var id) || id == Guid.Empty)
            throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA", "validacion", "validar_clave");
        var motivo = solicitud?.Motivo?.Trim();
        if (string.IsNullOrEmpty(perfilCodigo) || !Regex.IsMatch(perfilCodigo, @"\A[A-Z][A-Z0-9_]{0,79}\z")
            || string.IsNullOrEmpty(permisoCodigo) || !Regex.IsMatch(permisoCodigo, @"\A[A-Z][A-Z0-9_]{0,119}\z")
            || string.IsNullOrEmpty(motivo) || motivo.Length > 250 || motivo.Any(c => c > 255 || c == '\0')
            || solicitud!.EstadoEsperado is not ("ausente" or "activo" or "inactivo"))
            throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA", "validacion", "validar_intencion");
        return new()
        {
            Clave = id, Familia = "perfil_permiso", Operacion = operacion,
            PerfilCodigo = perfilCodigo, PermisoCodigo = permisoCodigo,
            Motivo = motivo, EstadoEsperado = solicitud.EstadoEsperado
        };
    }

    /// <summary>Valida delegación y estado antes del DML; los usuarios afectados son miembros con asignación activa.</summary>
    /// <param name="comando">Intención canónica del actor acreditado.</param>
    /// <param name="estado">Estado actual de esta base leído bajo exclusión y autorización viva.</param>
    /// <returns>Transición/no-op para el evento durable; cambiar una vía no invalida los JWT ni otras vías.</returns>
    private RbacResultadoComando DecidirTransicionPermisoPerfilRbac(RbacComandoCompartido comando, RbacEstadoPermisoPerfil estado)
    {
        guardas.ValidarDelegacionCambioPerfilRbac(comando.PerfilCodigo, estado.PerfilDelActor, [comando.PermisoCodigo!]);
        if (estado.Perfil is null || estado.Permiso is null)
            throw new RbacAdministracionException("RBAC_RECURSO_NO_ENCONTRADO", "recurso", "resolver_concesion");
        if (!estado.Perfil.Activo || !estado.Permiso.Activo)
            throw new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO", "recurso", "validar_estado");
        var anterior = estado.Relacion is null ? "ausente" : estado.Relacion.Activo ? "activo" : "inactivo";
        if (anterior != comando.EstadoEsperado)
            throw new RbacAdministracionException("RBAC_ESTADO_EN_CONFLICTO", "concurrencia", "comparar_expectativa");
        var actual = comando.Operacion == "asignar" ? "activo" : anterior == "ausente" ? "ausente" : "inactivo";
        return new()
        {
            PerfilId = estado.Perfil.Id, EstadoAnterior = anterior, EstadoActual = actual,
            CambioAplicado = anterior != actual, UsuariosAfectados = estado.UsuariosAfectados,
            RequiereNuevoLogin = anterior != actual
        };
    }
}
