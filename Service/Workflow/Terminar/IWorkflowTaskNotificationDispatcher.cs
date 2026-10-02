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

/// <summary>
/// Keeps the Workflow notification port resolvable while the email integration
/// rollout is disabled. It performs no I/O and preserves the pre-integration
/// termination response.
/// </summary>
public sealed class DisabledWorkflowTaskNotificationDispatcher : IWorkflowTaskNotificationDispatcher
{
    public Task<WorkflowTaskNotificationResult> DispatchAsync(
        TrustedWorkflowTaskNotificationReference reference,
        string workflowAlias,
        int companyId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return Task.FromResult(WorkflowTaskNotificationResult.NotRequested);
    }
}
