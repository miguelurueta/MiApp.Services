using MiApp.Models.Models.Workflow.Terminar;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Workflow.Terminar.Errors;

public sealed record WorkflowTerminationErrorDescriptor(
    string Code,
    string Type,
    string Message,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

/// <summary>
/// Stable, sanitized public error contract for the Normal transition. Descriptors
/// are selected only from typed service outcomes, never from exception text.
/// </summary>
public static class WorkflowTerminationErrorCatalog
{
    public const string ConfigurationIncomplete = "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE";
    public const string RequestInvalid = "WORKFLOW_REQUEST_INVALID";
    public const string AtomicityUnavailable = "WORKFLOW_ATOMICITY_UNAVAILABLE";
    public const string TaskNotFoundOrInactive = "WORKFLOW_TASK_NOT_FOUND_OR_INACTIVE";
    public const string AccessDenied = "WORKFLOW_TASK_ACCESS_DENIED";
    public const string ConnectorUnavailable = "WORKFLOW_CONNECTOR_NOT_AVAILABLE";
    public const string RuleValidationFailed = "WORKFLOW_RULE_VALIDATION_FAILED";
    public const string TransitionKindNotSupported = "WORKFLOW_TRANSITION_KIND_NOT_SUPPORTED";
    public const string ManagedDestinationUnavailable = "WORKFLOW_MANAGED_DESTINATION_UNAVAILABLE";
    public const string ConcurrencyConflict = "WORKFLOW_TASK_CONCURRENCY_CONFLICT";
    public const string IdempotencyConflict = "WORKFLOW_IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_PAYLOAD";
    public const string Unexpected = "WORKFLOW_TRANSACTION_UNEXPECTED_ERROR";
    public const string PreparationUnavailable = "WORKFLOW_TERMINATION_PREPARATION_UNAVAILABLE";
    public const string EventConfigurationInvalid = "WORKFLOW_EVENT_CONFIGURATION_INVALID";
    public const string FinalActivityMissing = "WORKFLOW_FINAL_ACTIVITY_MISSING";
    public const string FinalActivityAmbiguous = "WORKFLOW_FINAL_ACTIVITY_AMBIGUOUS";
    public const string PreviewTokenInvalid = "WORKFLOW_COMPLETION_PREVIEW_TOKEN_INVALID";
    public const string ResponseRequired = "WORKFLOW_RESPONSE_REQUIRED";
    public const string ResponseIncomplete = "WORKFLOW_RESPONSE_INCOMPLETE";
    public const string ResponseApprovalPending = "WORKFLOW_RESPONSE_APPROVAL_PENDING";

    private static readonly IReadOnlyDictionary<CompleteWorkflowTaskServiceStatus, WorkflowTerminationErrorDescriptor> ByStatus =
        new Dictionary<CompleteWorkflowTaskServiceStatus, WorkflowTerminationErrorDescriptor>
        {
            [CompleteWorkflowTaskServiceStatus.ConfigurationIncomplete] = Create(ConfigurationIncomplete, "Configuration", "La configuracion de transiciones esta incompleta.", "No es posible determinar las transiciones disponibles. Solicite revisar la configuracion.", 409, "configuration_incomplete"),
            [CompleteWorkflowTaskServiceStatus.InvalidRequest] = Create(RequestInvalid, "Validation", "La solicitud de terminación no es válida.", "Revise la información de la solicitud e intente nuevamente.", 400, "invalid_request"),
            [CompleteWorkflowTaskServiceStatus.AtomicityUnavailable] = Create(AtomicityUnavailable, "Technical", "La topología atómica no está disponible.", "La terminación no está disponible temporalmente. Intente más tarde.", 503, "atomicity_unavailable"),
            [CompleteWorkflowTaskServiceStatus.TaskNotFoundOrInactive] = Create(TaskNotFoundOrInactive, "Business", "La tarea no existe o no está activa.", "La tarea ya no está disponible para terminar.", 404, "task_not_available"),
            [CompleteWorkflowTaskServiceStatus.AccessDenied] = Create(AccessDenied, "Security", "El acceso a la tarea fue denegado.", "No tiene permisos para terminar esta tarea.", 403, "access_denied"),
            [CompleteWorkflowTaskServiceStatus.ConnectorUnavailable] = Create(ConnectorUnavailable, "Business", "El conector no está disponible.", "El destino seleccionado ya no está disponible.", 409, "connector_unavailable"),
            [CompleteWorkflowTaskServiceStatus.RuleValidationFailed] = Create(RuleValidationFailed, "Validation", "Las reglas de la transición no se cumplen.", "La tarea no cumple los requisitos para continuar.", 422, "rule_validation_failed"),
            [CompleteWorkflowTaskServiceStatus.DeferredOperation] = Create(TransitionKindNotSupported, "Validation", "La operación está fuera del alcance de la transición Normal.", "La operación solicitada no está disponible para esta tarea.", 422, "transition_not_supported"),
            [CompleteWorkflowTaskServiceStatus.ManagedDestinationUnavailable] = Create(ManagedDestinationUnavailable, "Business", "El destino gestionado no está disponible.", "El destino de la terminación ya no está disponible. Intente nuevamente.", 409, "managed_destination_unavailable"),
            [CompleteWorkflowTaskServiceStatus.ConcurrencyConflict] = Create(ConcurrencyConflict, "Business", "La tarea cambi? durante la transición.", "La tarea fue modificada por otra operación. Actualice e intente nuevamente.", 409, "concurrency_conflict"),
            [CompleteWorkflowTaskServiceStatus.IdempotencyConflict] = Create(IdempotencyConflict, "Business", "La clave de idempotencia no coincide con la solicitud original.", "La solicitud ya fue usada con datos distintos.", 409, "idempotency_conflict"),
            [CompleteWorkflowTaskServiceStatus.UnexpectedFailure] = Create(Unexpected, "Technical", "La transición no pudo completarse.", "No fue posible terminar la tarea. Intente nuevamente.", 500, "unexpected")
            ,[CompleteWorkflowTaskServiceStatus.PreparationUnavailable] = Create(PreparationUnavailable, "Technical", "La preparaci?n de terminación no está disponible.", "La terminación no está disponible temporalmente. Intente más tarde.", 503, "preparation_unavailable")
            ,[CompleteWorkflowTaskServiceStatus.EventConfigurationInvalid] = Create(EventConfigurationInvalid, "Validation", "La configuración de eventos de workflow no es válida.", "La transición no puede continuar por una configuración de eventos pendiente de corregir.", 422, "event_configuration_invalid")
            ,[CompleteWorkflowTaskServiceStatus.FinalActivityMissing] = Create(FinalActivityMissing, "Configuration", "La ruta no tiene una actividad final configurada.", "La ruta de la tarea no tiene una actividad final válida. Solicite revisar su configuración.", 422, "final_activity_missing")
            ,[CompleteWorkflowTaskServiceStatus.FinalActivityAmbiguous] = Create(FinalActivityAmbiguous, "Configuration", "La ruta tiene más de una actividad final configurada.", "La ruta de la tarea tiene una configuración final ambigua. Solicite revisarla.", 422, "final_activity_ambiguous")
            ,[CompleteWorkflowTaskServiceStatus.PreviewTokenInvalid] = Create(PreviewTokenInvalid, "Validation", "El token de preview no es válido.", "La información de la terminación venció o cambió. Intente nuevamente.", 409, "preview_token_invalid")
            ,[CompleteWorkflowTaskServiceStatus.ResponseRequired] = Create(ResponseRequired, "Business", "No existe una única respuesta aplicable.", "Debe registrar una respuesta válida antes de continuar.", 409, "response_required")
            ,[CompleteWorkflowTaskServiceStatus.ResponseIncomplete] = Create(ResponseIncomplete, "Business", "La respuesta no está completa o confirmada.", "Complete y confirme la respuesta antes de continuar.", 409, "response_incomplete")
            ,[CompleteWorkflowTaskServiceStatus.ResponseApprovalPending] = Create(ResponseApprovalPending, "Business", "La respuesta tiene aprobaciones pendientes.", "Complete las aprobaciones pendientes antes de continuar.", 409, "response_approval_pending")
        };

    public static WorkflowTerminationErrorDescriptor Get(CompleteWorkflowTaskServiceStatus status) =>
        ByStatus.TryGetValue(status, out var descriptor)
            ? descriptor
            : ByStatus[CompleteWorkflowTaskServiceStatus.UnexpectedFailure];

    private static WorkflowTerminationErrorDescriptor Create(
        string code,
        string type,
        string message,
        string userMessage,
        int httpStatus,
        string metaStatus) => new(code, type, message, userMessage, httpStatus, metaStatus);
}

public static partial class WorkflowTerminationErrorResponseFactory
{
    [GeneratedRegex("^[A-Za-z0-9._-]{1,128}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeRequestId();

    public static AppResponses<T> Create<T>(
        CompleteWorkflowTaskServiceResult result,
        string? requestId,
        string? field = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (result.IsSuccess)
        {
            throw new ArgumentException("A successful termination result does not have an error response.", nameof(result));
        }

        var descriptor = WorkflowTerminationErrorCatalog.Get(result.Status);
        var response = new AppResponses<T>
        {
            success = false,
            message = descriptor.Message,
            data = default!,
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Message = descriptor.Message,
                    UserMessage = descriptor.UserMessage,
                    Field = field
                }
            ],
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus,
                RequestId = NormalizeRequestId(requestId),
                ResponseVersion = "1.0",
                Metadata = result.Diagnostic is not null ? WorkflowTerminationDiagnostics.ToMetadata(result.Diagnostic)
                    : new Dictionary<string, object?> { ["Stage"] = "validation", ["Operation"] = "validate-termination", ["TechnicalCode"] = descriptor.Code, ["TechnicalDetail"] = descriptor.Message }
            }
        };
        response.errors = response.errors!.Concat(ProjectDetails(result.RuleViolations)).ToArray();
        return response;
    }

    private static IEnumerable<AppError> ProjectDetails(IReadOnlyList<ConnectorRuleViolation> violations)
    {
        var requirements = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["authorization"] = "autorización documental",
            ["digitalSignatureAuthorization"] = "autorización de firma digital",
            ["copyStructure"] = "copia de estructura documental",
            ["assignCaseFile"] = "asignación al expediente",
            ["digitalSignature"] = "firma digital",
            ["completeStructureCopy"] = "copia completa de estructura documental"
        };
        foreach (var violation in violations.Where(v => requirements.ContainsKey(v.Rule)
                && v.Code is "WORKFLOW_RULE_VALIDATION_FAILED" or "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE")
            .OrderBy(v => v.Rule, StringComparer.Ordinal)
            .ThenBy(v => v.Code == "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE" ? 0 : 1)
            .GroupBy(v => v.Rule, StringComparer.Ordinal).Select(g => g.First()).Take(6))
        {
            var description = violation.Code == "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE"
                ? $"Solicite revisar el validador del requisito de {requirements[violation.Rule]}."
                : $"Complete el requisito de {requirements[violation.Rule]} antes de terminar la tarea.";
            yield return new AppError { Type = "Validation", Code = violation.Code, Field = violation.Rule,
                Message = description, UserMessage = description };
        }
    }

    public static string NormalizeRequestId(string? requestId)
    {
        var candidate = requestId?.Trim();
        return candidate is not null && SafeRequestId().IsMatch(candidate)
            ? candidate
            : Guid.NewGuid().ToString("N");
    }
}
