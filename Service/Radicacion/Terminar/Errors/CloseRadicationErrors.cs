using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.Terminar;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.Radicacion.Terminar.Errors;

public sealed record CloseRadicationErrorDescriptor(string Code, string UserMessage, int HttpStatus);

public static class CloseRadicationErrorCatalog
{
    public static CloseRadicationErrorDescriptor Get(CloseRadicationFailureKind kind) => kind switch
    {
        CloseRadicationFailureKind.InvalidRequest => new("RADICATION_CLOSE_INVALID_REQUEST", "Revise los datos y confirme el cierre del radicado.", 400),
        CloseRadicationFailureKind.AccessDenied => new("RADICATION_CLOSE_ACCESS_DENIED", "No tiene permiso para cerrar este radicado.", 403),
        CloseRadicationFailureKind.NotFound => new("RADICATION_CLOSE_NOT_FOUND", "El radicado solicitado no está disponible.", 404),
        CloseRadicationFailureKind.PolicyMismatch => new("RADICATION_CLOSE_POLICY_MISMATCH", "La configuración actual no permite cerrar este radicado.", 409),
        CloseRadicationFailureKind.ConcurrencyConflict => new("RADICATION_CLOSE_CONCURRENCY_CONFLICT", "El radicado cambió o está siendo procesado. Consulte su estado antes de reintentar.", 409),
        CloseRadicationFailureKind.IdempotencyConflict => new("RADICATION_CLOSE_IDEMPOTENCY_CONFLICT", "La solicitud ya fue utilizada con datos diferentes.", 409),
        CloseRadicationFailureKind.AtomicityUnavailable => new("RADICATION_CLOSE_ATOMICITY_UNAVAILABLE", "El cierre no está disponible por una condición de configuración. Contacte al administrador.", 503),
        _ => new("RADICATION_CLOSE_UNEXPECTED_ERROR", "No fue posible confirmar el cierre. Reintente la misma solicitud.", 500)
    };
}

/// <summary>Sanitization by controlled vocabulary, before any output or truncation.</summary>
public static class CloseRadicationSanitizacion
{
    private static readonly IReadOnlyDictionary<string, string> Details = new Dictionary<string, string>
    {
        ["REQUEST_INVALID"] = "La solicitud no cumple el contrato de cierre.",
        ["CLAIMS_INVALID"] = "No se pudo resolver la identidad autenticada.",
        ["ALIAS_NOT_ALLOWED"] = "El contexto de datos no está habilitado.",
        ["USER_RELATION_UNAVAILABLE"] = "No existe una relación de usuario válida.",
        ["STATE_NOT_FOUND"] = "No se encontró el estado solicitado.",
        ["OWNER_MISMATCH"] = "El usuario no es propietario del estado solicitado.",
        ["PAYLOAD_HASH_MISMATCH"] = "La solicitud idempotente tiene parámetros incompatibles.",
        ["INTENT_NOT_COMPLETED"] = "La intención existente no está completada.",
        ["CANONICAL_RESULT_INVALID"] = "El resultado persistido no cumple el contrato.",
        ["STATE_NOT_OPEN"] = "El estado ya no permite un cierre nuevo.",
        ["CLOSE_POLICY_NOT_APPLICABLE"] = "La clasificación actual no corresponde al cierre de Radicación.",
        ["NON_TRANSACTIONAL_TABLE"] = "Una tabla participante no permite garantizar atomicidad.",
        ["SCHEMA_COLUMNS_MISMATCH"] = "Las columnas de persistencia no coinciden con el contrato.",
        ["SCHEMA_COLUMN_MISMATCH"] = "Una columna de persistencia tiene una definición incompatible.",
        ["SCHEMA_INDEX_MISMATCH"] = "Falta un índice compatible con el contrato.",
        ["AUDIT_FOREIGN_KEY_UNAVAILABLE"] = "La relación de integridad de auditoría no está disponible.",
        ["EFFECTIVE_PRIVILEGES_UNAVAILABLE"] = "Los permisos efectivos no permiten la operación atómica.",
        ["PROVIDER_UNSUPPORTED"] = "El proveedor configurado no está habilitado para este comando.",
        ["CONNECTION_UNSUPPORTED"] = "La conexión no permite ejecutar el comando atómico.",
        ["CONDITIONAL_UPDATE_LOST"] = "La actualización condicional no afectó exactamente un estado.",
        ["INTENT_COMPLETION_LOST"] = "La intención no pudo completarse de forma condicional.",
        ["INSERT_IDENTITY_UNAVAILABLE"] = "La escritura no devolvió un identificador válido.",
        ["DUPLICATE_INTENT"] = "Otra operación obtuvo la intención de cierre.",
        ["DATABASE_CONCURRENCY_CONFLICT"] = "La base de datos detectó un conflicto de concurrencia.",
        ["DATABASE_OPERATION_FAILED"] = "Falló la operación de persistencia en la etapa indicada.",
        ["DATABASE_TABLE_UNAVAILABLE"] = "Una tabla requerida no está disponible.",
        ["DATABASE_COLUMN_UNAVAILABLE"] = "Una columna requerida no está disponible.",
        ["DATABASE_PERMISSION_DENIED"] = "La base de datos rechazó el permiso necesario.",
        ["COMMIT_OUTCOME_UNKNOWN"] = "No se pudo confirmar el resultado del commit; debe consultarse mediante la misma intención.",
        ["UNEXPECTED_FAILURE"] = "Ocurrió un fallo no clasificado en la operación de cierre."
    };
    public static (string Code, string Detail) Diagnostic(string code) => Details.TryGetValue(code, out var detail)
        ? (code, detail) : ("UNEXPECTED_FAILURE", Details["UNEXPECTED_FAILURE"]);
    public static string Stage(string stage) => stage is "validation" or "authorization" or "topology" or "idempotency"
        or "policy" or "reservation" or "update" or "audit" or "completion" or "commit" ? stage : "operation";
    public static string RequestId(string? value) => value != null && Regex.IsMatch(value, @"\A[A-Za-z0-9_.:-]{1,128}\z")
        ? value : Guid.NewGuid().ToString("N");
}

public static class CloseRadicationErrorResponseFactory
{
    public static AppResponses<T> Create<T>(CloseRadicationException failure, string requestId)
    {
        var descriptor = CloseRadicationErrorCatalog.Get(failure.Kind);
        var diagnostic = CloseRadicationSanitizacion.Diagnostic(failure.TechnicalCode);
        return new()
        {
            success = false, message = descriptor.Code,
            errors = [new AppError { Code = descriptor.Code, UserMessage = descriptor.UserMessage,
                Message = diagnostic.Detail, Type = descriptor.HttpStatus >= 500 ? "Technical" : "Business" }],
            meta = new AppMeta { Status = "error", RequestId = requestId, ResponseVersion = "1.0",
                Metadata = new() { ["Stage"] = CloseRadicationSanitizacion.Stage(failure.Stage), ["Operation"] = "CloseRadication",
                    ["TechnicalCode"] = diagnostic.Code, ["TechnicalDetail"] = diagnostic.Detail,
                    ["RollbackFailed"] = failure.RollbackFailure != null } }
        };
    }
}
