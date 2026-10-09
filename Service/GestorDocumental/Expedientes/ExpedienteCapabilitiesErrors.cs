using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public sealed record ExpedienteCapabilitiesErrorDescriptor(
    string Code,
    string Type,
    string Phase,
    string Field,
    string TechnicalMessage,
    string UserMessage,
    string ProbableCause,
    string SuggestedAction,
    int HttpStatus,
    string MetaStatus);

public static class ExpedienteCapabilitiesErrorCatalog
{
    public const string ContextInvalid = "EXPEDIENTE_CAPABILITIES_CONTEXT_INVALID";
    public const string ScopeUnresolved = "EXPEDIENTE_CAPABILITIES_SCOPE_UNRESOLVED";
    public const string UnexpectedError = "EXPEDIENTE_CAPABILITIES_UNEXPECTED_ERROR";

    private static readonly IReadOnlyDictionary<string, ExpedienteCapabilitiesErrorDescriptor> Items =
        new[]
        {
            D(ContextInvalid, "Security", "claims", "context",
                "The authenticated user context is incomplete.",
                "No fue posible resolver el contexto autenticado.",
                "Falta un claim obligatorio o su valor no es válido.",
                "Renueve la sesión y vuelva a intentar.", 400, "invalid_request"),
            D(ScopeUnresolved, "Security", "scope", "scopeInstrumentos",
                "The effective archival scope could not be resolved.",
                "No fue posible resolver el alcance autorizado.",
                "El usuario no tiene un alcance archivístico vigente.",
                "Solicite la revisión de sus áreas autorizadas.", 403, "forbidden"),
            D(UnexpectedError, "Technical", "capabilities", "capabilities",
                "The expediente capabilities operation failed.",
                "No fue posible consultar las capacidades de expedientes.",
                "Ocurrió un error interno no controlado.",
                "Intente nuevamente e informe el requestId a soporte.", 500, "error")
        }.ToDictionary(item => item.Code, StringComparer.Ordinal);

    public static IReadOnlyCollection<ExpedienteCapabilitiesErrorDescriptor> All => Items.Values.ToArray();

    public static ExpedienteCapabilitiesErrorDescriptor Resolve(string? code) =>
        code is not null && Items.TryGetValue(code, out var descriptor)
            ? descriptor
            : Items[UnexpectedError];

    private static ExpedienteCapabilitiesErrorDescriptor D(
        string code, string type, string phase, string field, string technicalMessage,
        string userMessage, string probableCause, string suggestedAction, int httpStatus,
        string metaStatus) =>
        new(code, type, phase, field, technicalMessage, userMessage, probableCause,
            suggestedAction, httpStatus, metaStatus);
}

public static class ExpedienteCapabilitiesErrorResponseFactory
{
    private static readonly Regex SensitiveContent = new(
        @"([A-Za-z]:\\[^\s\""']+|\\\\[^\s\""']+|\b(SELECT|INSERT|UPDATE|DELETE)\b[\s\S]*|\b(password|token|authorization|connection\s*string|server|database)\b\s*[:=]\s*[^\s,;]+|\s+at\s+[\w\.<>\+]+\([^\)]*\))",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static AppResponses<ExpedienteCapabilitiesDto> Build(
        string code, string? requestId, string? technicalDetail = null)
    {
        var descriptor = ExpedienteCapabilitiesErrorCatalog.Resolve(code);
        var safeRequestId = EnsureRequestId(requestId);
        _ = Sanitize(technicalDetail);

        return new AppResponses<ExpedienteCapabilitiesDto>
        {
            success = false,
            message = descriptor.TechnicalMessage,
            data = null!,
            meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = safeRequestId, Total = 0 },
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Field = descriptor.Field,
                    Message = descriptor.TechnicalMessage,
                    UserMessage = descriptor.UserMessage
                }
            ]
        };
    }

    public static int ResolveHttpStatus(string? code) =>
        ExpedienteCapabilitiesErrorCatalog.Resolve(code).HttpStatus;

    public static string EnsureRequestId(string? requestId)
    {
        if (string.IsNullOrWhiteSpace(requestId)) return Guid.NewGuid().ToString("N");
        var normalized = Regex.Replace(requestId.Trim(), @"[^A-Za-z0-9._:-]", "-");
        return normalized.Length <= 128 ? normalized : normalized[..128];
    }

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sanitized = SensitiveContent.Replace(value.Trim(), "[redacted]");
        return sanitized.Length <= 300 ? sanitized : sanitized[..300];
    }
}
