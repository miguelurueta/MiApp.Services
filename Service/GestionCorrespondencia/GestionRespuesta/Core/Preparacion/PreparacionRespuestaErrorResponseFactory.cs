using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;

public sealed record PreparacionErrorDescriptor(string Code, string UserMessage, int HttpStatus);

public static class PreparacionRespuestaErrorCatalog
{
    public static PreparacionErrorDescriptor Resolve(string code) => code switch
    {
        "PREPARACION_REQUEST_INVALID" => new(code, "La solicitud de preparación no es válida.", 400),
        "PREPARACION_FORBIDDEN" => new(code, "No tiene acceso a esta respuesta.", 403),
        "PREPARACION_CONTEXT_CONFLICT" => new(code, "La respuesta no corresponde a la tarea solicitada.", 409),
        _ => new("PREPARACION_READ_FAILED", "No fue posible preparar el formulario. Intente nuevamente.", 500)
    };
}

public static class PreparacionRespuestaErrorResponseFactory
{
    public static AppResponses<PreparacionRespuestaDto?> Failure(string code, string requestId,
        LecturaPreparacion operation = LecturaPreparacion.Contexto, Exception? cause = null)
    {
        var descriptor = PreparacionRespuestaErrorCatalog.Resolve(code);
        if (cause is LecturaPreparacionException read) operation = read.Operation;
        // Reutiliza la clasificación tipada de proveedores. Nunca copiar mensajes de excepciones.
        var diagnostic = cause is null ? null : WorkflowTerminationDiagnostics.FromException(cause);
        var technical = diagnostic?.Cause switch
        {
            WorkflowFailureCause.Timeout => "DEPENDENCY_TIMEOUT",
            WorkflowFailureCause.MissingSchemaObject => "SCHEMA_UNAVAILABLE",
            WorkflowFailureCause.AccessDenied => "DATABASE_ACCESS_DENIED",
            WorkflowFailureCause.ConnectionUnavailable => "CONNECTION_UNAVAILABLE",
            _ => null
        };
        var operationName = operation.ToString(); // Enum interno, no texto suministrado por cliente/proveedor.
        var metadata = new Dictionary<string, object?>
        {
            ["Stage"] = "preparacion", ["Operation"] = operationName,
            ["TechnicalDetail"] = descriptor.HttpStatus < 500 ? descriptor.UserMessage
                : $"No fue posible completar la lectura de {operationName}."
        };
        if (technical is not null) metadata["TechnicalCode"] = technical;
        return new()
        {
            success = false, message = descriptor.Code, data = null,
            meta = new() { RequestId = requestId, Status = descriptor.HttpStatus < 500 ? "rejected" : "error", Metadata = metadata },
            errors = [new AppError { Code = descriptor.Code, UserMessage = descriptor.UserMessage,
                Message = descriptor.UserMessage, Type = descriptor.HttpStatus < 500 ? "Validation" : "Technical" }]
        };
    }

    public static int HttpStatus(AppResponses<PreparacionRespuestaDto?> response)
        => response.success ? 200 : PreparacionRespuestaErrorCatalog.Resolve(response.message).HttpStatus;
}
