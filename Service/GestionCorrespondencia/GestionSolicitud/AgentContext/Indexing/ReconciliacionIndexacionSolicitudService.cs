using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.Indexing;

/// <summary>Seguimiento acotado de contextos admitidos desde los workers comunes existentes.</summary>
public interface IReconciliacionIndexacionSolicitudService
{
    /// <summary>Recupera hasta cinco trabajos vencidos y revalida identidad/inventario antes de proyectar.</summary>
    /// <param name="alias">Alias configurado del ciclo de fondo.</param>
    /// <param name="cancelacion">Cancelación de cierre del worker.</param>
    /// <returns>Cantidad de reservas intentadas; no inicia un barrido histórico de contextos no admitidos.</returns>
    Task<int> ReconciliarPendientesAsync(string alias, CancellationToken cancelacion = default);
}

/// <summary>Consume seguimiento durable y autoriza nuevamente; no ejecuta OCR ni conserva un JWT de admisión.</summary>
/// <param name="trabajos">Leases y reintentos en la tabla de eventos de solicitud.</param>
/// <param name="actores">Cuentas y relaciones vigentes obtenidas desde servidor.</param>
/// <param name="indexador">Caso de uso existente con listado, ACL, disponibilidad y CAS.</param>
/// <param name="opciones">Mapa de ámbitos y habilitación del núcleo común.</param>
/// <param name="http">Contexto asíncrono usado por los resolutores legacy del usuario actual.</param>
/// <param name="logger">Diagnóstico controlado sin payload, alias, identidad personal ni excepción cruda.</param>
public sealed class ReconciliacionIndexacionSolicitudService(ISeguimientoIndexacionSolicitudRepository trabajos,
    IActorIndexacionSolicitudRepository actores, ISolicitudDocumentalContextIndexingService indexador,
    IOptions<StorageProcessingOptions> opciones, IHttpContextAccessor http,
    ILogger<ReconciliacionIndexacionSolicitudService> logger) : IReconciliacionIndexacionSolicitudService
{
    /// <summary>Trabaja en el scope del worker, sin apropiarse de un contexto HTTP existente ni admitir contextos ajenos.</summary>
    /// <param name="alias">Alias conocido por el mapa de ámbitos del servidor.</param>
    /// <param name="cancelacion">Cancelación del ciclo.</param>
    /// <returns>Reservas procesadas hasta el límite de cinco; la siguiente iteración recupera lo restante desde la base.</returns>
    public async Task<int> ReconciliarPendientesAsync(string alias, CancellationToken cancelacion = default)
    {
        cancelacion.ThrowIfCancellationRequested();
        if (http.HttpContext is not null) throw new StorageProcessingException("SOLICITUD_INDEXACION_SOLO_SEGUNDO_PLANO");
        if (!opciones.Value.Enabled || !opciones.Value.BaseScopes.TryGetValue(alias, out var clave)) return 0;
        var ambito = new StorageProcessingScope(alias.Trim().ToLowerInvariant(), StorageProcessingCanonicalIdentity.Required(clave, 120));
        var cantidad = 0;
        for (; cantidad < 5; cantidad++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var trabajo = await trabajos.ReservarSiguienteAsync(ambito, "solicitud-worker:" + Guid.NewGuid().ToString("N"), cancelacion);
            if (trabajo is null) break;
            var requestId = "solicitud:" + trabajo.Evento.Id + ":" + trabajo.Ciclo;
            try
            {
                var cuenta = await actores.ConsultarActorVigenteAsync(ambito, trabajo.Seguimiento, cancelacion);
                if (cuenta?.CuentaVigente != true) throw new StorageProcessingException("SOLICITUD_INDEXACION_ACTOR_REVOCADO");
                var actor = ReconstruirActorSolicitud(ambito, trabajo.Seguimiento, cuenta);
                http.HttpContext = new DefaultHttpContext { User = actor, TraceIdentifier = requestId };
                var entrada = new SolicitudDocumentalContextRequestDto { ResolutionSource = trabajo.Seguimiento.Origen,
                    Radicado = trabajo.Seguimiento.Radicado, Tipo = trabajo.Seguimiento.Tipo,
                    IdRutaWorkflow = trabajo.Seguimiento.RutaWorkflow, IdTareaWorkflow = trabajo.Seguimiento.TareaWorkflow,
                    IdRespuestaRadicado = trabajo.Seguimiento.RespuestaRadicado, WorkflowAccessMode = trabajo.Seguimiento.ModoWorkflow };
                await indexador.ReconciliarContextoSolicitudAsync(entrada, actor, requestId, requestId,
                    new() { EventoId = trabajo.Evento.Id, Propietario = trabajo.Evento.LeaseOwner!, Ciclo = trabajo.Ciclo }, cancelacion);
            }
            catch (OperationCanceledException) when (cancelacion.IsCancellationRequested) { throw; }
            catch (Exception causa)
            {
                var codigo = ObtenerCodigoReconciliacion(causa);
                var revocado = codigo is "SOLICITUD_INDEXACION_ACTOR_REVOCADO" or "SOL_CTX_FORBIDDEN" or "SOL_CTX_NOT_FOUND"
                    or "GD_DOCUMENT_CONTEXT_NOT_FOUND" or "GD_DOCUMENT_CONTEXT_FORBIDDEN";
                await trabajos.RegistrarFalloAsync(ambito, trabajo, revocado, cancelacion);
                logger.LogWarning("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus}",
                    requestId, trabajo.Seguimiento.UsuarioGestion, "reconcile", "ReconciliarPendientesSolicitud",
                    revocado ? "SOLICITUD_INDEXACION_ACTOR_REVOCADO" : "SOLICITUD_INDEXACION_REINTENTO", revocado ? "stale" : "pending");
            }
            finally { http.HttpContext = null; }
        }
        return cantidad;
    }

    /// <summary>Forma un principal interno con identidad y relaciones recién consultadas; no reutiliza permisos retenidos.</summary>
    /// <param name="ambito">Base actual autorizada por configuración.</param>
    /// <param name="seguimiento">Identificadores admitidos previamente.</param>
    /// <param name="cuenta">Cuenta vigente y permiso actual de Gestión de respuesta.</param>
    /// <returns>Principal exclusivo de esta ejecución de fondo, sin token ni credenciales.</returns>
    private static ClaimsPrincipal ReconstruirActorSolicitud(StorageProcessingScope ambito, SolicitudSeguimientoIndexacion seguimiento, SolicitudActorIndexacion cuenta)
    {
        var claims = new List<Claim> { new("usuarioid", seguimiento.UsuarioGestion.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("IdUsuarioDa", seguimiento.UsuarioDocumental.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("emp", seguimiento.Empresa.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("mod", seguimiento.Modulo.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new("login", cuenta.Login), new("defaulalias", ambito.Alias),
            new("IdUsuarioRadicador", cuenta.Radicador.ToString(System.Globalization.CultureInfo.InvariantCulture)) };
        if (!string.IsNullOrWhiteSpace(cuenta.AliasWorkflow)) claims.Add(new("defaulaliaswf", cuenta.AliasWorkflow));
        if (cuenta.PermiteGestionRespuesta) claims.Add(new(DocuArchiClaimTypes.permisos, DocuArchiPermissionsRA.GESTION_RESPUESTA));
        return new(new ClaimsIdentity(claims, "solicitud-worker"));
    }

    /// <summary>Clasifica únicamente códigos internos existentes y recorre causas sin registrar sus mensajes.</summary>
    /// <param name="causa">Excepción disponible del intento.</param>
    /// <returns>Código interno para decidir revocación o reintento; desconocido permanece genérico.</returns>
    private static string ObtenerCodigoReconciliacion(Exception causa)
    {
        for (var actual = causa; actual is not null; actual = actual.InnerException!)
            if (actual is StorageProcessingException conocida) return conocida.Code;
        return "SOLICITUD_INDEXACION_REINTENTO";
    }
}
