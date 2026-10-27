using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Consulta;

public static class RespuestaHistoricalContextErrorResponseFactory
{
    public static AppResponses<RespuestaHistoricalContextResponseDto> Failure(string code, string requestId, string detail, object[]? upstreamErrors)
    {
        var descriptor = RespuestaHistoricalContextErrorCatalog.Resolve(code);
        var diagnostic = upstreamErrors?.OfType<AgentContextReadDiagnostic>().FirstOrDefault();
        var cause = diagnostic?.Cause;
        var operationName = diagnostic?.Operation ?? "read-context";
        var secondary = cause is DatabaseOperationDiagnosticException transaction ? transaction.Diagnostic.Secondary.Count : 0;
        if (cause is DatabaseOperationDiagnosticException operation) { operationName = operation.Diagnostic.Operation; cause = operation.Diagnostic.Cause; }
        if (cause is AgentContextRepositoryFailure repository) { operationName = repository.Operation; cause = repository.InnerException; }
        var technical = Classify(cause);
        var metadata = new Dictionary<string, object?> {
            ["Stage"] = "context-read", ["Operation"] = operationName,
            ["TechnicalDetail"] = technical.Detail
        };
        if (technical.Code is not null) metadata["TechnicalCode"] = technical.Code;
        if (secondary > 0) metadata["SecondaryFailureCount"] = secondary;
        return new() {
            success = false,
            message = $"{descriptor.TechnicalMessage}. Code={descriptor.Code}. RequestId={requestId}",
            data = new() { RequestId = requestId, ContextStatus = "failed", DatosFaltantes = [descriptor.UserMessage] },
            meta = new() { Status = descriptor.MetaStatus, RequestId = requestId, Metadata = metadata },
            errors = [new AppError { Type = descriptor.Type, Code = descriptor.Code, Message = technical.Detail,
                UserMessage = descriptor.UserMessage, Field = "contextoHistorico" }]
        };
    }
    private static (string? Code, string Detail) Classify(Exception? cause)
    {
        // Only controlled descriptions and numeric provider codes cross HTTP. Never project provider messages.
        while (cause is not null)
        {
            if (cause.GetType().FullName == "MySql.Data.MySqlClient.MySqlException"
                && cause.GetType().GetProperty("Number")?.GetValue(cause) is int number)
                return ($"MYSQL_{number}", "La base de datos no pudo completar la operacion de contexto.");
            if (cause is UnauthorizedAccessException) return ("CONTEXT_ACCESS_DENIED", "No se pudo autorizar la lectura de contexto.");
            if (cause is TimeoutException) return ("CONTEXT_READ_TIMEOUT", "La lectura de contexto excedio el tiempo disponible.");
            cause = cause.InnerException;
        }
        return (null, "No hay un diagnostico tecnico verificable disponible.");
    }
    public static string Sanitize(string? detail) => "Detalle tecnico no publicado; consulte el diagnostico controlado.";
}
