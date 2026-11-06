using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.Radicacion.Tramite.Errors;

/// <summary>Proyecta motivos controlados de expediente relacionado conservando el contrato existente del alta.</summary>
public static class ExpedienteRelacionadoRadicacionErrors
{
    private static readonly IReadOnlyDictionary<string, string> Motivos = new Dictionary<string, string>
    {
        ["REQUIRED"] = "El trámite exige seleccionar un expediente relacionado.",
        ["INVALID"] = "Seleccione un expediente relacionado con una identidad válida.",
        ["NOT_FOUND"] = "El expediente relacionado no existe.",
        ["NOT_AVAILABLE"] = "El expediente relacionado no está activo para esta relación.",
        ["INCONSISTENT"] = "No fue posible confirmar la identidad y el código del expediente relacionado.",
        ["DEPENDENCY_UNAVAILABLE"] = "No está disponible el lector del expediente relacionado.",
        ["QUERY_FAILED"] = "No fue posible validar el expediente relacionado."
    };

    /// <summary>Construye un rechazo con mensaje funcional, diagnóstico permitido y correlación, sin serializar la causa ni el texto del cliente.</summary>
    /// <param name="motivo">Clave controlada de obligatoriedad, identidad, disponibilidad o consulta.</param>
    /// <param name="requestId">Identificador de la petición usado también en el evento del servicio.</param>
    /// <param name="causa">Excepción interna opcional cuya cadena se clasifica mediante el diagnóstico existente de Expedientes.</param>
    /// <returns>Respuesta compatible con errores y datos nulos; los fallos sin causa declaran esa limitación explícitamente.</returns>
    public static AppResponses<RegistrarRadicacionEntranteResponseDto> CrearRespuestaFalloExpedienteRelacionado(
        string motivo, string requestId, Exception? causa = null)
    {
        if (!Motivos.TryGetValue(motivo, out var mensaje)) { motivo = "QUERY_FAILED"; mensaje = Motivos[motivo]; }
        var codigo = "RADICACION_EXPEDIENTE_" + motivo;
        var consultaFallida = motivo == "QUERY_FAILED";
        var metadata = causa == null ? new Dictionary<string, object?>() : ExpedienteDetailDiagnostic.From(causa).ToMetadata();
        metadata["Stage"] = consultaFallida ? "lookup" : motivo == "DEPENDENCY_UNAVAILABLE" ? "configuration" : "validation";
        metadata["Operation"] = consultaFallida ? "consultar-expediente-radicacion" : "validar-expediente-radicacion";
        if (causa == null)
        {
            metadata["TechnicalCode"] = consultaFallida ? "EXPEDIENTE_LOOKUP_CAUSE_UNAVAILABLE" : codigo;
            metadata["TechnicalDetail"] = consultaFallida ? "La consulta del expediente no pudo completarse; no se dispone de una causa más precisa." : mensaje;
        }
        return new()
        {
            success = false, message = mensaje, data = null!,
            errors = [new AppError { Code = codigo, UserMessage = mensaje, Message = mensaje, Field = "expedienteRelacionado", Type = consultaFallida ? "Technical" : "Validation" }],
            meta = new AppMeta { Status = "ERROR", RequestId = requestId, ResponseVersion = "1.0", Metadata = metadata }
        };
    }
}
