using System.Diagnostics;
using System.Security.Claims;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext.DocumentExtraction;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Expone el caso de uso HTTP preparado sin introducir una dependencia inversa hacia metadata.</summary>
public interface IConsultaContextoPreparadoSolicitudService
{
    /// <summary>Obtiene contexto autorizado y limitado desde resultados comunes, sin preparar ni escribir documentos.</summary>
    /// <param name="solicitud">Referencias y controles públicos; la validación de metadata admite rechazar un valor null.</param>
    /// <param name="actor">Principal del servidor que acredita los permisos y el ámbito.</param>
    /// <param name="requestId">Correlación segura suministrada por la frontera HTTP.</param>
    /// <param name="cancelacion">Cancelación del cliente, propagada durante toda la lectura.</param>
    /// <returns>Sobre compatible con datos preparados o diagnóstico seguro de rechazo/fallo, sin texto obsoleto.</returns>
    Task<AppResponses<SolicitudDocumentalContextResponseDto>> ConsultarContextoPreparadoSolicitudAsync(
        SolicitudDocumentalContextRequestDto? solicitud, ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default);
}

/// <summary>Orquesta el lector preparado y la fábrica existente; conserva el servicio de metadata como dependencia del lector.</summary>
/// <param name="extraccion">Adaptador existente que autoriza, lee referencias y revalida la vigencia.</param>
/// <param name="errores">Catálogo y diagnóstico compartidos con el endpoint de solicitud.</param>
/// <param name="logger">Registro estructurado sin texto documental, secretos ni rutas.</param>
public sealed class ConsultaContextoPreparadoSolicitudService(ISolicitudDocumentalExtractionService extraccion,
    SolicitudDocumentalContextErrorResponseFactory errores, ILogger<ConsultaContextoPreparadoSolicitudService> logger)
    : IConsultaContextoPreparadoSolicitudService
{
    /// <summary>Publica el resultado preparado y traduce causas conservadas a los códigos/HTTP de la frontera existente.</summary>
    /// <param name="solicitud">Referencias originales y flags; ninguna entrada concede autorización.</param>
    /// <param name="actor">Identidad autenticada que valida el caso de uso de metadata reutilizado.</param>
    /// <param name="requestId">Correlación de la petición; no se obtiene del body.</param>
    /// <param name="cancelacion">Cancelación que no se transforma en respuesta exitosa ni vacío documental.</param>
    /// <returns>AppResponses con mensaje SOL_CTX_OK o error de catálogo, causa interna y diagnóstico sanitizado.</returns>
    public async Task<AppResponses<SolicitudDocumentalContextResponseDto>> ConsultarContextoPreparadoSolicitudAsync(
        SolicitudDocumentalContextRequestDto? solicitud, ClaimsPrincipal actor, string requestId, CancellationToken cancelacion = default)
    {
        var reloj = Stopwatch.StartNew();
        var usuarioId = ObtenerUsuarioCorrelacionSolicitud(actor);
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            // Metadata conserva precedencia de autenticación/claims/request y admite rechazar null.
            var datos = await extraccion.LeerReferenciasPreparadasAsync(solicitud!, actor, requestId, cancelacion);
            cancelacion.ThrowIfCancellationRequested();
            if (datos is null) throw new InvalidOperationException("PREPARED_RESULT_MISSING");
            logger.LogInformation("requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} documentsReturned={DocumentsReturned} fragmentsReturned={FragmentsReturned}",
                requestId, usuarioId, "prepared-read", "ConsultarContextoPreparadoSolicitud", "NONE",
                datos.AgentContext.ContextStatus, reloj.ElapsedMilliseconds, datos.Documents.Count, datos.Documents.Sum(d => d.Fragments.Count));
            return new() { success = true, message = "SOL_CTX_OK", data = datos,
                meta = new() { RequestId = requestId, Status = datos.AgentContext.ContextStatus, ResponseVersion = "1.0" }, errors = [] };
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested) { throw; }
        catch (Exception causa)
        {
            var codigo = causa is StorageProcessingException controlada ? controlada.Code : "SOL_CTX_READ_FAILED";
            var etapa = causa.Data["SolicitudMetadataStage"] is string original
                && original is "validate" or "context" or "read-rows" or "read-total" or "boundary" or "action" ? original : "prepared-read";
            return errores.CrearErrorSolicitud(codigo, requestId, etapa, causa, usuarioId, reloj.ElapsedMilliseconds);
        }
    }

    /// <summary>Obtiene un identificador de logging solo si el claim es único y positivo; no concede permisos.</summary>
    /// <param name="actor">Principal que sigue siendo validado por el servicio de metadata.</param>
    /// <returns>Identificador acreditable para correlación o cero si no pudo resolverse sin ambigüedad.</returns>
    private static int ObtenerUsuarioCorrelacionSolicitud(ClaimsPrincipal actor)
    {
        var valores = actor.Claims.Where(c => c.Type.Equals("usuarioid", StringComparison.OrdinalIgnoreCase)).Select(c => c.Value).ToArray();
        return valores.Length == 1 && int.TryParse(valores[0], out var usuario) && usuario > 0 ? usuario : 0;
    }
}
