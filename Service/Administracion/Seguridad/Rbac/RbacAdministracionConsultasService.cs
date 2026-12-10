using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Casos de consulta administrativos con contexto, validación y diagnóstico compatibles.</summary>
public interface IRbacAdministracionConsultasService
{
    /// <summary>Autoriza el principal y consulta la proyección propia de una de las rutas de lectura.</summary>
    /// <param name="principal">Principal autenticado.</param>
    /// <param name="tipo">Ruta fija elegida por la acción.</param>
    /// <param name="filtro">Filtros públicos cerrados.</param>
    /// <param name="perfilCodigo">Perfil de ruta, cuando corresponde.</param>
    /// <param name="usuarioId">Destinatario de ruta, nunca el actor.</param>
    /// <param name="requestId">Correlación creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Estado y contrato público compatible, con causa controlada en fallos.</returns>
    Task<RbacRespuestaHttp> ConsultarProyeccionAdministrativaRbacAsync(ClaimsPrincipal principal, RbacConsultaTipo tipo, RbacConsultaFiltroDto filtro,
        string? perfilCodigo, uint usuarioId, string requestId, CancellationToken cancellationToken = default);
}

/// <summary>Orquesta contexto y consulta sin SQL; el repositorio verifica autoridad vigente dentro de la unidad.</summary>
/// <param name="resolver">Acreditación de ámbito de Gestión.</param>
/// <param name="repository">Consulta de persistencia autorizada.</param>
/// <param name="mapper">Mapeo de proyecciones propias.</param>
/// <param name="errores">Catálogo/fábrica de diagnóstico seguro.</param>
/// <param name="gestion">Revisión opcional del impacto; las consultas históricas no la requieren.</param>
public sealed class RbacAdministracionConsultasService(IRbacAdministracionContextoResolver resolver,
    IRbacAdministracionConsultasRepository repository, IMapper mapper, IRbacErrorResponseFactory errores, IRbacGestionPerfilesService? gestion = null) : IRbacAdministracionConsultasService
{
    /// <summary>Exige capacidad del token, ámbito acreditado y autoridad actual; distingue vacío, ausencia y fuente caída.</summary>
    /// <param name="principal">Principal validado.</param>
    /// <param name="tipo">Consulta elegida por la acción.</param>
    /// <param name="filtro">Filtros del contrato.</param>
    /// <param name="perfilCodigo">Recurso perfil de la ruta.</param>
    /// <param name="usuarioId">Recurso persona de Gestión.</param>
    /// <param name="requestId">Correlación del servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Respuesta serializable sin diagnósticos internos.</returns>
    public async Task<RbacRespuestaHttp> ConsultarProyeccionAdministrativaRbacAsync(ClaimsPrincipal principal, RbacConsultaTipo tipo, RbacConsultaFiltroDto filtro,
        string? perfilCodigo, uint usuarioId, string requestId, CancellationToken cancellationToken = default)
    {
        var reloj = Stopwatch.StartNew();
        RbacAdministracionContexto? contexto = null;
        try
        {
            if (principal.Identity?.IsAuthenticated != true)
                throw new RbacAdministracionException("RBAC_NO_AUTENTICADO", "identidad", "consultar_rbac");
            var capacidad = tipo == RbacConsultaTipo.Auditoria ? RbacCapacidades.AuditoriaConsultar : RbacCapacidades.Consultar;
            if (!principal.HasClaim("perm", capacidad))
                throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA", "autorizacion", "consultar_rbac");
            contexto = resolver.ResolverContextoAcreditadoAdministracionRbac(principal);
            ValidarFiltrosConsultaAdministrativaRbac(tipo, filtro, perfilCodigo, usuarioId);
            var criterios = new RbacConsultaCriterios { Tipo = tipo, PerfilCodigo = perfilCodigo ?? filtro.PerfilCodigo,
                UsuarioId = usuarioId, Page = filtro.Page, PageSize = filtro.PageSize, Buscar = filtro.Buscar,
                Activo = filtro.Activo, RelacionActiva = filtro.RelacionActiva, EstadoAsignacion = filtro.EstadoAsignacion, Modulo = filtro.Modulo,
                Origen = filtro.Origen, Familia = filtro.Familia, ActorId = filtro.ActorId, DestinatarioId = filtro.DestinatarioId,
                DesdeUtc = filtro.DesdeUtc, HastaUtc = filtro.HastaUtc };
            RbacConsultaPagina pagina;
            object datos;
            Dictionary<string,object?>? metadata=null;
            if(filtro.OperacionImpacto is not null) {
                if(gestion is null)throw new RbacAdministracionException("RBAC_DEPENDENCIA_NO_DISPONIBLE","consulta","revisar_impacto");
                var revision=await gestion.ConsultarRevisionImpactoPerfilRbacAsync(principal,perfilCodigo!,filtro.OperacionImpacto,filtro.UsuarioImpactoId,cancellationToken).ConfigureAwait(false);
                datos=revision.Perfil;pagina=new RbacConsultaPagina([],1);
                metadata=new(){["Impacto"]=revision.Impacto};
            } else {
                pagina=await repository.ConsultarProyeccionAdministrativaRbacAsync(contexto,criterios,cancellationToken).ConfigureAwait(false);
                datos = tipo switch {
                RbacConsultaTipo.Perfil => mapper.Map<RbacPerfilDto>(pagina.Filas.Single()),
                RbacConsultaTipo.Perfiles => mapper.Map<RbacPerfilDto[]>(pagina.Filas),
                RbacConsultaTipo.Permisos => mapper.Map<RbacPermisoDto[]>(pagina.Filas),
                RbacConsultaTipo.PerfilPermisos => mapper.Map<RbacPerfilPermisoDto[]>(pagina.Filas),
                RbacConsultaTipo.PerfilUsuarios => mapper.Map<RbacMiembroDto[]>(pagina.Filas),
                RbacConsultaTipo.UsuarioPerfiles => mapper.Map<RbacUsuarioPerfilDto[]>(pagina.Filas),
                RbacConsultaTipo.UsuarioEfectivos => mapper.Map<RbacPermisoEfectivoDto[]>(pagina.Filas),
                RbacConsultaTipo.PerfilCatalogoPermisos => mapper.Map<RbacPermisoContextualDto[]>(pagina.Filas),
                RbacConsultaTipo.Usuarios => mapper.Map<RbacUsuarioSeleccionDto[]>(pagina.Filas),
                RbacConsultaTipo.Auditoria => mapper.Map<RbacEventoDto[]>(pagina.Filas),
                _ => throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA", "validacion", "seleccionar_consulta")
            };
            }
            return new(200, new AppResponses<object> { success = true, message = "OK", data = datos,
                meta = new() { Status = "success", RequestId = requestId, Total = pagina.Total, Page = filtro.Page, PageSize = filtro.PageSize, Metadata = metadata } });
        }
        catch (Exception causa) when (causa is not OperationCanceledException)
        { return errores.CrearRespuestaErrorAdministrativoRbac(causa, requestId, reloj.ElapsedMilliseconds, contexto?.ActorId); }
    }

    /// <summary>Valida límites, códigos, fechas y aplicabilidad de filtros; no ignora criterios de otra ruta.</summary>
    /// <param name="tipo">Consulta fija.</param>
    /// <param name="f">Filtros públicos.</param>
    /// <param name="perfil">Código de recurso.</param>
    /// <param name="usuario">ID positivo cuando la ruta es de persona.</param>
    private static void ValidarFiltrosConsultaAdministrativaRbac(RbacConsultaTipo tipo, RbacConsultaFiltroDto f, string? perfil, uint usuario)
    {
        var invalido = !Enum.IsDefined(tipo) || f.Page < 1 || f.PageSize is < 1 or > 100
            || (long)(f.Page - 1) * f.PageSize > int.MaxValue || f.Buscar?.Length > 120 || f.Modulo?.Length > 80
            || (f.ActorId == 0) || (f.DestinatarioId == 0)
            || (f.DesdeUtc.HasValue && f.HastaUtc.HasValue && f.DesdeUtc >= f.HastaUtc)
            || (f.Origen is not null && f.Origen is not ("gestion" or "historico"))
            || (f.Familia is not null && f.Familia is not ("perfil" or "usuario_perfil" or "perfil_permiso"));
        if (tipo is RbacConsultaTipo.Perfil or RbacConsultaTipo.PerfilPermisos or RbacConsultaTipo.PerfilUsuarios or RbacConsultaTipo.PerfilCatalogoPermisos)
            invalido |= !Regex.IsMatch(perfil ?? "", @"\A[A-Z][A-Z0-9_]{0,79}\z");
        if (f.PerfilCodigo is not null) invalido |= !Regex.IsMatch(f.PerfilCodigo, @"\A[A-Z][A-Z0-9_]{0,79}\z");
        if (tipo is RbacConsultaTipo.UsuarioPerfiles or RbacConsultaTipo.UsuarioEfectivos) invalido |= usuario == 0;
        if (tipo != RbacConsultaTipo.Auditoria) invalido |= f.Origen is not null || f.Familia is not null || f.ActorId.HasValue
            || f.DestinatarioId.HasValue || f.DesdeUtc.HasValue || f.HastaUtc.HasValue;
        if(tipo is not (RbacConsultaTipo.Auditoria or RbacConsultaTipo.UsuarioPerfiles))invalido |= f.PerfilCodigo is not null;
        if(f.OperacionImpacto is not null || f.UsuarioImpactoId.HasValue)
            invalido |= tipo!=RbacConsultaTipo.Perfil || f.OperacionImpacto is not ("asignar" or "revocar" or "activar" or "desactivar")
                || (f.OperacionImpacto is "asignar" or "revocar")!=f.UsuarioImpactoId.HasValue || f.UsuarioImpactoId==0;
        if (tipo is not (RbacConsultaTipo.Permisos or RbacConsultaTipo.PerfilPermisos or RbacConsultaTipo.UsuarioEfectivos or RbacConsultaTipo.PerfilCatalogoPermisos)) invalido |= f.Modulo is not null;
        if (tipo is not (RbacConsultaTipo.PerfilPermisos or RbacConsultaTipo.PerfilUsuarios or RbacConsultaTipo.UsuarioPerfiles)) invalido |= f.RelacionActiva.HasValue;
        if (f.EstadoAsignacion is not null)
            invalido |= tipo != RbacConsultaTipo.PerfilCatalogoPermisos || f.EstadoAsignacion is not ("activo" or "inactivo" or "ausente" or "sin_asignar");
        if (tipo == RbacConsultaTipo.Perfil) invalido |= f.Page != 1 || f.Buscar is not null || f.Activo.HasValue;
        if (invalido) throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA", "validacion", "validar_filtros");
    }
}
