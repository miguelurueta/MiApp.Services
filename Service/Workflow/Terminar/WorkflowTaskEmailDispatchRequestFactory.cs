using System.Globalization;
using MiApp.DTOs.DTOs.Email.Core;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public interface IWorkflowTaskEmailDispatchRequestFactory
{
    SolicitudEnvioCorreoDto Create(
        WorkflowTaskNotificationProjection projection,
        IReadOnlyList<WorkflowTaskNotificationRecipient> recipients,
        WorkflowTaskNotificationMessage message);
}

/// <summary>
/// Maps trusted Workflow notification data to the existing email-dispatch
/// contract. Sender, provider and delivery type remain owned by that service.
/// </summary>
public sealed class WorkflowTaskEmailDispatchRequestFactory
    : IWorkflowTaskEmailDispatchRequestFactory
{
    public const string ProcessCode = "NOTIFICACION_TAREA_WORKFLOW";
    public const string BusinessEntity = "workflow_tarea";

    public SolicitudEnvioCorreoDto Create(
        WorkflowTaskNotificationProjection projection,
        IReadOnlyList<WorkflowTaskNotificationRecipient> recipients,
        WorkflowTaskNotificationMessage message)
    {
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(recipients);
        ArgumentNullException.ThrowIfNull(message);
        if (!projection.HasConsistentDestination)
            throw new ArgumentException(
                "The Workflow notification destination is inconsistent.",
                nameof(projection));
        if (recipients.Count == 0)
            throw new ArgumentException(
                "At least one validated recipient is required.",
                nameof(recipients));
        if (string.IsNullOrWhiteSpace(message.Subject)
            || string.IsNullOrWhiteSpace(message.HtmlBody)
            || string.IsNullOrWhiteSpace(message.TextBody))
            throw new ArgumentException(
                "The Workflow notification message is incomplete.",
                nameof(message));

        var taskId = projection.TaskId.ToString(CultureInfo.InvariantCulture);
        var stateId = projection.CreatedStateId.ToString(CultureInfo.InvariantCulture);
        var correlationId = $"workflow-task:{taskId}:state:{stateId}";
        var idempotencyKey = $"workflow-task-email:v1:{taskId}:state:{stateId}";

        return new SolicitudEnvioCorreoDto
        {
            CodigoProceso = ProcessCode,
            EntidadNegocio = BusinessEntity,
            IdEntidadNegocio = taskId,
            NumeroRadicado = projection.Radicado,
            ReferenciaFuncional = $"workflow_tarea:{taskId}:estado:{stateId}",
            CorrelationId = correlationId,
            IdempotencyKey = idempotencyKey,
            FromEmail = null,
            FromName = null,
            To = recipients.Select(value => new CorreoDestinatarioDto
            {
                Email = value.Email,
                Name = value.DisplayName
            }).ToArray(),
            Cc = [],
            Bcc = [],
            Subject = message.Subject,
            HtmlBody = message.HtmlBody,
            TextBody = message.TextBody,
            ProveedorEnvio = null,
            TipoEnvio = null,
            RequiereCertificado = false
        };
    }
}
