using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

/// <summary>
/// Requests durable registration of a Workflow task email after the
/// transition transaction has committed.
/// </summary>
public interface IWorkflowTaskNotificationDispatcher
{
    Task<WorkflowTaskNotificationResult> DispatchAsync(
        TrustedWorkflowTaskNotificationReference reference,
        string workflowAlias,
        int companyId,
        CancellationToken cancellationToken);
}
