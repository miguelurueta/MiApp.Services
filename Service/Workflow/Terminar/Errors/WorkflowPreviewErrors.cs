using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Workflow.Terminar.Errors;

public sealed record WorkflowPreviewErrorDescriptor(
    string Code,
    string Type,
    string TechnicalMessage,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

public static class WorkflowPreviewErrorCatalog
{
    public const string TaskIdInvalid = "WORKFLOW_TASK_ID_INVALID";
    public const string AccessDenied = "WORKFLOW_TASK_ACCESS_DENIED";
    public const string TaskNotFoundOrInactive = "WORKFLOW_TASK_NOT_FOUND_OR_INACTIVE";
    public const string ConfigurationIncomplete = "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE";
    public const string Unexpected = "WORKFLOW_PREVIEW_UNEXPECTED_ERROR";

    private static readonly IReadOnlyDictionary<WorkflowPreviewServiceStatus, WorkflowPreviewErrorDescriptor> Values =
        new Dictionary<WorkflowPreviewServiceStatus, WorkflowPreviewErrorDescriptor>
        {
            [WorkflowPreviewServiceStatus.ConcurrencyConflict] = New("WORKFLOW_TASK_CONCURRENCY_CONFLICT", "Concurrency", "La tarea cambio durante la consulta.", "Actualice la tarea e intente nuevamente.", 409, "concurrency_conflict"),
            [WorkflowPreviewServiceStatus.InvalidTaskId] = New(TaskIdInvalid, "Validation", "El identificador de tarea no es valido.", "Seleccione una tarea valida.", 400, "invalid_task_id"),
            [WorkflowPreviewServiceStatus.AccessDenied] = New(AccessDenied, "Security", "El acceso a la tarea fue denegado.", "No tiene permisos para consultar esta tarea.", 403, "access_denied"),
            [WorkflowPreviewServiceStatus.TaskNotFoundOrInactive] = New(TaskNotFoundOrInactive, "Business", "La tarea no existe o no esta activa.", "La tarea ya no esta disponible.", 404, "task_not_available"),
            [WorkflowPreviewServiceStatus.ConfigurationIncomplete] = New(ConfigurationIncomplete, "Configuration", "La configuracion de transiciones esta incompleta.", "No es posible determinar las transiciones disponibles. Solicite revisar la configuracion.", 409, "configuration_incomplete"),
            [WorkflowPreviewServiceStatus.UnexpectedFailure] = New(Unexpected, "Technical", "No fue posible consultar el preview de transiciones.", "No fue posible consultar las transiciones. Intente nuevamente.", 500, "unexpected_error")
        };

    public static WorkflowPreviewErrorDescriptor Get(WorkflowPreviewServiceStatus status) =>
        Values.TryGetValue(status, out var value) ? value : Values[WorkflowPreviewServiceStatus.UnexpectedFailure];

    public static IReadOnlyCollection<WorkflowPreviewErrorDescriptor> All => Values.Values.ToArray();

    private static WorkflowPreviewErrorDescriptor New(
        string code, string type, string technical, string user, int http, string meta) =>
        new(code, type, technical, user, http, meta);
}

public static partial class WorkflowPreviewErrorResponseFactory
{
    [GeneratedRegex("^[A-Za-z0-9_-]{8,96}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeRequestId();

    public static AppResponses<T> Create<T>(WorkflowPreviewServiceResult result, string? requestId)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.IsSuccess) throw new ArgumentException("A successful preview has no error response.", nameof(result));
        var descriptor = WorkflowPreviewErrorCatalog.Get(result.Status);
        return new AppResponses<T>
        {
            success = false,
            message = descriptor.TechnicalMessage,
            data = default!,
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Message = descriptor.TechnicalMessage,
                    UserMessage = descriptor.UserMessage,
                    Field = result.Status == WorkflowPreviewServiceStatus.InvalidTaskId ? "idTarea" : null
                }
            ],
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus,
                RequestId = Normalize(requestId),
                ResponseVersion = "1.0"
            }
        };
    }

    private static string Normalize(string? requestId)
    {
        var value = requestId?.Trim();
        return value is not null && SafeRequestId().IsMatch(value) ? value : Guid.NewGuid().ToString("N");
    }
}
