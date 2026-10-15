using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using System.Text.RegularExpressions;

namespace MiApp.Services.Service.Radicacion.Terminar.Errors;

public sealed record RadicationCompletionPolicyErrorDescriptor(
    string Code,
    string Type,
    string TechnicalMessage,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

public static class RadicationCompletionPolicyErrorCatalog
{
    public const string Disabled = "RADICACION_COMPLETION_POLICY_DISABLED";
    public const string NotConfigured = "RADICACION_COMPLETION_POLICY_NOT_CONFIGURED";
    public const string Conflict = "RADICACION_COMPLETION_POLICY_CONFLICT";
    public const string RecordUnavailable = "RADICACION_RECORD_NOT_FOUND_OR_NOT_AVAILABLE";
    public const string AccessDenied = "RADICACION_COMPLETION_ACCESS_DENIED";
    public const string WorkflowTaskNotActive = "WORKFLOW_TASK_NOT_ACTIVE";
    public const string ManagedDestinationUnavailable = "WORKFLOW_MANAGED_DESTINATION_UNAVAILABLE";
    public const string PreviewTokenInvalid = "WORKFLOW_COMPLETION_PREVIEW_TOKEN_INVALID";
    public const string Unexpected = "RADICACION_COMPLETION_POLICY_UNEXPECTED";

    private static readonly IReadOnlyDictionary<string, RadicationCompletionPolicyErrorDescriptor> Descriptors =
        new Dictionary<string, RadicationCompletionPolicyErrorDescriptor>(StringComparer.Ordinal)
        {
            [Disabled] = Create(Disabled, "FeatureFlag", "La política de terminación está deshabilitada.", "La funcionalidad no está disponible actualmente.", 503, "feature_disabled"),
            [NotConfigured] = Create(NotConfigured, "Business", "No existe configuración de terminación válida.", "La terminación no está configurada para este radicado.", 400, "not_configured"),
            [Conflict] = Create(Conflict, "Business", "La configuración de terminación es contradictoria.", "La terminación no puede resolverse con la configuración actual.", 409, "conflict"),
            [RecordUnavailable] = Create(RecordUnavailable, "Business", "El estado de radicación no está disponible.", "No fue posible consultar la política de terminación.", 404, "not_available"),
            [AccessDenied] = Create(AccessDenied, "Security", "Acceso no autorizado a la política de terminación.", "No tiene permisos para consultar esta política.", 403, "access_denied"),
            [WorkflowTaskNotActive] = Create(WorkflowTaskNotActive, "Business", "La tarea Workflow no está activa o disponible.", "La tarea asociada no está disponible para continuar.", 409, "workflow_task_not_active"),
            [ManagedDestinationUnavailable] = Create(ManagedDestinationUnavailable, "Business", "No fue posible resolver un destino gestionado.", "No fue posible preparar el destino de la terminación.", 503, "managed_destination_unavailable"),
            [PreviewTokenInvalid] = Create(PreviewTokenInvalid, "Validation", "El token de preview no es válido.", "La información de la terminación venció o no es válida. Intente nuevamente.", 409, "preview_token_invalid"),
            [Unexpected] = Create(Unexpected, "Technical", "Error inesperado de la política de terminación.", "No fue posible consultar la política de terminación.", 500, "unexpected")
        };

    public static RadicationCompletionPolicyErrorDescriptor Get(string code)
    {
        return Descriptors.TryGetValue(code, out var descriptor)
            ? descriptor
            : Descriptors[Unexpected];
    }

    private static RadicationCompletionPolicyErrorDescriptor Create(
        string code,
        string type,
        string technicalMessage,
        string userMessage,
        int httpStatus,
        string metaStatus)
    {
        return new RadicationCompletionPolicyErrorDescriptor(
            code,
            type,
            technicalMessage,
            userMessage,
            httpStatus,
            metaStatus);
    }
}

public static partial class RadicationCompletionPolicyErrorResponseFactory
{
    [GeneratedRegex("^[A-Za-z0-9_-]{8,96}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeRequestId();

    public static AppResponses<T> Create<T>(string code, string requestId, string? field = null)
    {
        var descriptor = RadicationCompletionPolicyErrorCatalog.Get(code);
        var safeRequestId = NormalizeRequestId(requestId);
        return new AppResponses<T>
        {
            success = false,
            message = $"{descriptor.TechnicalMessage} Code={descriptor.Code}; requestId={safeRequestId}",
            data = default!,
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Message = descriptor.TechnicalMessage,
                    UserMessage = descriptor.UserMessage,
                    Field = field
                }
            ],
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus,
                RequestId = safeRequestId,
                ResponseVersion = "1.0"
            }
        };
    }

    private static string NormalizeRequestId(string? requestId)
    {
        var candidate = requestId?.Trim();
        return candidate is not null && SafeRequestId().IsMatch(candidate)
            ? candidate
            : Guid.NewGuid().ToString("N");
    }
}
