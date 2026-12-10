using System.Diagnostics;
using System.Security.Claims;
using System.Text.RegularExpressions;
using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Casos de uso de perfiles y membresías que consumen seguridad, auditoría e idempotencia compartidas.</summary>
public interface IRbacGestionPerfilesService
{
    /// <summary>Asigna o reactiva explícitamente el perfil a un tercero, conservando sus demás perfiles.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión, distinta del actor para concesiones.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> AsignarPerfilAUsuarioGestionRbacAsync(ClaimsPrincipal principal,string perfilCodigo,uint usuarioId,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Revoca solo la relación indicada o registra no-op sin alterar su autoría original.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión, distinta del actor para concesiones.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> RevocarPerfilDeUsuarioGestionRbacAsync(ClaimsPrincipal principal,string perfilCodigo,uint usuarioId,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Crea un perfil vacío e inactivo con código único y evento atómico.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> CrearPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,RbacCrearPerfilDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Edita únicamente nombre y descripción con metadatos y estado esperados.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> EditarMetadatosPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacEditarPerfilDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Activa un perfil tras revisar todas las concesiones que recuperarían efecto.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> ActivarPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Desactiva globalmente el perfil preservando relaciones e historia.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Envelope público del comando confirmado o error sanitizado.</returns>
    Task<RbacRespuestaHttp> DesactivarPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default);

    /// <summary>Autoriza consulta y operación para revisar impacto en el detalle de perfil existente.</summary>
    /// <param name="principal">Principal validado.</param>
    /// <param name="perfilCodigo">Perfil objetivo.</param>
    /// <param name="operacion">Asignar/revocar/activar/desactivar, sin ejecutar el comando.</param>
    /// <param name="usuarioId">Destinatario positivo solo para operaciones de membresía.</param>
    /// <param name="cancellationToken">Cancelación de la lectura.</param>
    /// <returns>Detalle y resumen públicos del mismo snapshot; propaga causa a la fábrica sin exponer datos personales ni filas internas.</returns>
    Task<(RbacPerfilDto Perfil,RbacImpactoGestionDto Impacto)> ConsultarRevisionImpactoPerfilRbacAsync(ClaimsPrincipal principal,string perfilCodigo,string operacion,uint? usuarioId,CancellationToken cancellationToken=default);
}

/// <summary>Orquesta validación y reglas sin SQL ni nueva infraestructura de seguridad.</summary>
/// <param name="resolver">Resolución acreditada de identidad/ámbito.</param>
/// <param name="repository">Persistencia específica sobre unidad compartida.</param>
/// <param name="impacto">Cálculo y guardas sobre instantáneas completas.</param>
/// <param name="mapper">Proyección de resultados externos.</param>
/// <param name="errores">Catálogo/fábrica de error existente.</param>
public sealed class RbacGestionPerfilesService(IRbacAdministracionContextoResolver resolver,IRbacGestionPerfilesRepository repository,
    IRbacImpactoGestionService impacto,IMapper mapper,IRbacErrorResponseFactory errores) : IRbacGestionPerfilesService
{
    /// <summary>Asigna o reactiva explícitamente el perfil a un tercero, conservando sus demás perfiles.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión, distinta del actor para concesiones.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> AsignarPerfilAUsuarioGestionRbacAsync(ClaimsPrincipal principal,string perfilCodigo,uint usuarioId,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_USUARIO_ASIGNAR",clave,requestId,id=>new(){Clave=id,Familia="usuario_perfil",Operacion="asignar",PerfilCodigo=perfilCodigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,DestinatarioId=usuarioId,HuellaImpactoEsperada=solicitud.HuellaImpactoEsperada},cancellationToken);

    /// <summary>Revoca solo la relación indicada o registra no-op sin alterar su autoría original.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="usuarioId">Persona destinataria de Gestión, distinta del actor para concesiones.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> RevocarPerfilDeUsuarioGestionRbacAsync(ClaimsPrincipal principal,string perfilCodigo,uint usuarioId,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_USUARIO_REVOCAR",clave,requestId,id=>new(){Clave=id,Familia="usuario_perfil",Operacion="revocar",PerfilCodigo=perfilCodigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,DestinatarioId=usuarioId,HuellaImpactoEsperada=solicitud.HuellaImpactoEsperada},cancellationToken);

    /// <summary>Crea un perfil vacío e inactivo con código único y evento atómico.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> CrearPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,RbacCrearPerfilDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_PERFIL_CREAR",clave,requestId,id=>new(){Clave=id,Familia="perfil",Operacion="crear",PerfilCodigo=solicitud.Codigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,Nombre=solicitud.Nombre,Descripcion=solicitud.Descripcion},cancellationToken);

    /// <summary>Edita únicamente nombre y descripción con metadatos y estado esperados.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> EditarMetadatosPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacEditarPerfilDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_PERFIL_EDITAR",clave,requestId,id=>new(){Clave=id,Familia="perfil",Operacion="editar",PerfilCodigo=perfilCodigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,Nombre=solicitud.Nombre,Descripcion=solicitud.Descripcion,NombreEsperado=solicitud.NombreEsperado,DescripcionEsperada=solicitud.DescripcionEsperada},cancellationToken);

    /// <summary>Activa un perfil tras revisar todas las concesiones que recuperarían efecto.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> ActivarPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_PERFIL_ESTADO",clave,requestId,id=>new(){Clave=id,Familia="perfil",Operacion="activar",PerfilCodigo=perfilCodigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,HuellaImpactoEsperada=solicitud.HuellaImpactoEsperada},cancellationToken);

    /// <summary>Desactiva globalmente el perfil preservando relaciones e historia.</summary>
    /// <param name="principal">Principal autenticado; aporta actor y ámbito, nunca la ruta o el cuerpo.</param>
    /// <param name="perfilCodigo">Código canónico del perfil objetivo.</param>
    /// <param name="solicitud">Intención cerrada con motivo y expectativas explícitas.</param>
    /// <param name="clave">GUID D del header Idempotency-Key.</param>
    /// <param name="requestId">Correlación actual creada por el servidor.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>Resultado público con HTTP original, incluidos no-op y replay autorizados.</returns>
    public Task<RbacRespuestaHttp> DesactivarPerfilAdministrativoRbacAsync(ClaimsPrincipal principal,string perfilCodigo,RbacCambioEstadoDto solicitud,string? clave,string requestId,CancellationToken cancellationToken=default)
        => EjecutarIntencionGestionRbacAsync(principal,"ADM_RBAC_PERFIL_ESTADO",clave,requestId,id=>new(){Clave=id,Familia="perfil",Operacion="desactivar",PerfilCodigo=perfilCodigo,Motivo=solicitud.Motivo,EstadoEsperado=solicitud.EstadoEsperado,HuellaImpactoEsperada=solicitud.HuellaImpactoEsperada},cancellationToken);

    /// <summary>Autoriza consulta y operación para revisar impacto en el detalle de perfil existente.</summary>
    /// <param name="principal">Principal validado.</param>
    /// <param name="perfilCodigo">Perfil objetivo.</param>
    /// <param name="operacion">Asignar/revocar/activar/desactivar, sin ejecutar el comando.</param>
    /// <param name="usuarioId">Destinatario positivo solo para operaciones de membresía.</param>
    /// <param name="cancellationToken">Cancelación de la lectura.</param>
    /// <returns>Detalle y resumen públicos del mismo snapshot; propaga causa a la fábrica sin exponer datos personales ni filas internas.</returns>
    public async Task<(RbacPerfilDto Perfil,RbacImpactoGestionDto Impacto)> ConsultarRevisionImpactoPerfilRbacAsync(ClaimsPrincipal principal,string perfilCodigo,string operacion,uint? usuarioId,CancellationToken cancellationToken=default)
    {
        var capacidad=operacion switch {"asignar"=>"ADM_RBAC_USUARIO_ASIGNAR","revocar"=>"ADM_RBAC_USUARIO_REVOCAR",
            "activar" or "desactivar"=>"ADM_RBAC_PERFIL_ESTADO",_=>throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","seleccionar_revision")};
        var contexto=AcreditarActorConCapacidadGestionRbac(principal,capacidad);
        if(!principal.HasClaim("perm",RbacCapacidades.Consultar))throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA","autorizacion","revisar_impacto");
        if(!Regex.IsMatch(perfilCodigo,@"\A[A-Z][A-Z0-9_]{0,79}\z") || (operacion is "asignar" or "revocar")!=usuarioId.HasValue || usuarioId==0)
            throw new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","validar_revision");
        var comando=new RbacComandoCompartido {Familia=usuarioId.HasValue ? "usuario_perfil" : "perfil",Operacion=operacion,PerfilCodigo=perfilCodigo,DestinatarioId=usuarioId};
        var resultado=await repository.ConsultarRevisionImpactoGestionRbacAsync(contexto,comando,capacidad,
            estado=>impacto.CalcularImpactoEfectivoGestionRbac(contexto,comando,estado),cancellationToken).ConfigureAwait(false);
        var estado=resultado.Estado;
        var perfil=estado.Perfiles.Single(p=>p.Codigo==perfilCodigo);
        var publico=mapper.Map<RbacPerfilDto>(perfil);
        publico.PermisosVinculados=estado.Concesiones.LongCount(c=>c.PerfilId==perfil.Id);
        publico.PermisosActivos=estado.Concesiones.LongCount(c=>c.PerfilId==perfil.Id && c.Activo && estado.Permisos.Any(p=>p.Id==c.PermisoId && p.Activo));
        publico.UsuariosVinculados=estado.Membresias.LongCount(m=>m.PerfilId==perfil.Id);
        publico.UsuariosActivos=estado.Membresias.LongCount(m=>m.PerfilId==perfil.Id && m.Activo && estado.Personas.Any(p=>p.Id==m.UsuarioId && p.Activo));
        return (publico,mapper.Map<RbacImpactoGestionDto>(resultado.Impacto));
    }

    /// <summary>Resuelve identidad antes de datos, valida intención y proyecta el resultado durable sin reconsultar después del commit.</summary>
    /// <param name="principal">Principal autenticado.</param>
    /// <param name="capacidad">Capacidad fija elegida por el caso de uso.</param>
    /// <param name="clave">Clave explícita de la intención; debe ser un GUID D distinto de cero, con causa interna controlada si falta o es inválida.</param>
    /// <param name="requestId">Correlación actual.</param>
    /// <param name="crearComando">Construcción interna a partir del DTO cerrado.</param>
    /// <param name="cancellationToken">Cancelación cooperativa.</param>
    /// <returns>HTTP y envelope compatibles, o error con causa preservada y diagnóstico público controlado.</returns>
    private async Task<RbacRespuestaHttp> EjecutarIntencionGestionRbacAsync(ClaimsPrincipal principal,string capacidad,string? clave,string requestId,
        Func<Guid,RbacComandoCompartido> crearComando,CancellationToken cancellationToken)
    {
        var reloj=Stopwatch.StartNew();RbacAdministracionContexto? contexto=null;
        try {
            contexto=AcreditarActorConCapacidadGestionRbac(principal,capacidad);
            if(!Guid.TryParseExact(clave,"D",out var id) || id==Guid.Empty)
            {
                var error=new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","validar_clave");
                error.Data["rbac.validation.reason"]=string.IsNullOrWhiteSpace(clave) ? "clave_ausente" : "clave_invalida";
                throw error;
            }
            var comando=crearComando(id);ValidarIntencionGestionPerfilRbac(comando);
            var confirmado=await repository.EjecutarGestionPerfilOAsignacionRbacAsync(contexto,comando,requestId,
                estado=>impacto.CalcularImpactoEfectivoGestionRbac(contexto,comando,estado),cancellationToken).ConfigureAwait(false);
            return new(confirmado.Resultado.EstadoHttp,new AppResponses<object> {success=true,message="OK",data=mapper.Map<RbacResultadoGestionDto>(confirmado),
                meta=new(){Status="success",RequestId=requestId}});
        }catch(Exception causa)when(causa is not OperationCanceledException) {
            return errores.CrearRespuestaErrorAdministrativoRbac(causa,requestId,reloj.ElapsedMilliseconds,contexto?.ActorId);
        }
    }

    /// <summary>Exige capacidad exacta del token y deriva actor/ámbito del principal acreditado.</summary>
    /// <param name="principal">Principal autenticado.</param>
    /// <param name="capacidad">Código reservado exigido por la operación.</param>
    /// <returns>Contexto del servidor; la persistencia vuelve a verificar autoridad vigente.</returns>
    private RbacAdministracionContexto AcreditarActorConCapacidadGestionRbac(ClaimsPrincipal principal,string capacidad)
    {
        if(principal.Identity?.IsAuthenticated!=true)throw new RbacAdministracionException("RBAC_NO_AUTENTICADO","identidad","gestionar_rbac");
        if(!principal.HasClaim("perm",capacidad))throw new RbacAdministracionException("RBAC_OPERACION_NO_AUTORIZADA","autorizacion","gestionar_rbac");
        return resolver.ResolverContextoAcreditadoAdministracionRbac(principal);
    }

    /// <summary>Rechaza cuerpos incompletos/ambiguos antes de persistir; conserva la causa controlada del motivo inválido sin copiar su valor ni normalizar códigos o expectativas.</summary>
    /// <param name="c">Intención construida por un caso de uso específico.</param>
    private static void ValidarIntencionGestionPerfilRbac(RbacComandoCompartido c)
    {
        var tieneImpacto=c.Familia=="usuario_perfil" || c.Operacion is "activar" or "desactivar";
        if(string.IsNullOrEmpty(c.PerfilCodigo) || !Regex.IsMatch(c.PerfilCodigo,@"\A[A-Z][A-Z0-9_]{0,79}\z")
            || string.IsNullOrWhiteSpace(c.Motivo) || c.Motivo.Length>250 || c.EstadoEsperado is not ("ausente" or "activo" or "inactivo")
            || c.DestinatarioId==0 || tieneImpacto && (c.HuellaImpactoEsperada is null || !Regex.IsMatch(c.HuellaImpactoEsperada,@"\A[a-f0-9]{64}\z"))
            || c.Operacion=="crear" && c.EstadoEsperado!="ausente" || c.Familia=="perfil" && c.Operacion!="crear" && c.EstadoEsperado=="ausente"
            || c.Operacion is "crear" or "editar" && (string.IsNullOrWhiteSpace(c.Nombre) || c.Nombre.Length>120)
            || c.Operacion=="editar" && (string.IsNullOrWhiteSpace(c.NombreEsperado) || c.NombreEsperado.Length>120)
            || new[]{c.Motivo,c.Nombre,c.Descripcion,c.NombreEsperado,c.DescripcionEsperada}.Any(x=>x is not null && (x.Length>250 || x.Any(ch=>ch>255 || ch=='\0'))))
        {
            var error=new RbacAdministracionException("RBAC_SOLICITUD_INVALIDA","validacion","validar_intencion");
            if(string.IsNullOrWhiteSpace(c.Motivo)) error.Data["rbac.validation.reason"]="motivo_ausente";
            else if(c.Motivo.Length>250) error.Data["rbac.validation.reason"]="motivo_largo";
            else if(c.Motivo.Any(ch=>ch>255 || ch=='\0')) error.Data["rbac.validation.reason"]="motivo_caracteres";
            throw error;
        }
    }
}
