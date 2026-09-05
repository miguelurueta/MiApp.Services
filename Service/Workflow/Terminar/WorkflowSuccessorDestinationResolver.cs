using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowSuccessorDestinationStatus
{
    Ready = 1,
    Missing = 2,
    Ambiguous = 3,
    Inactive = 4,
    BalancingDeferred = 5
}

public sealed record WorkflowSuccessorDestinationResult(
    WorkflowSuccessorDestinationStatus Status,
    int? WorkflowUserId,
    int? WorkflowGroupId)
{
    public bool IsReady => Status == WorkflowSuccessorDestinationStatus.Ready
        && ((WorkflowUserId is > 0) != (WorkflowGroupId is > 0));
}

public interface IWorkflowSuccessorDestinationResolver
{
    Task<WorkflowSuccessorDestinationResult> ResolveOrdinaryAsync(
        ResolvedTransitionConnector connector,
        int routeId,
        string workflowAlias,
        CancellationToken cancellationToken);
}

public sealed class WorkflowSuccessorDestinationResolver(
    IWorkflowSuccessorDestinationRepository repository)
    : IWorkflowSuccessorDestinationResolver
{
    public async Task<WorkflowSuccessorDestinationResult> ResolveOrdinaryAsync(
        ResolvedTransitionConnector connector,
        int routeId,
        string workflowAlias,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connector);
        cancellationToken.ThrowIfCancellationRequested();
        if (routeId <= 0 || string.IsNullOrWhiteSpace(workflowAlias)
            || connector.DestinationActivityId <= 0 || !connector.PermissionEffective)
        {
            return Missing();
        }

        if (connector.DestinationWorkflowUserId is > 0)
        {
            var active = await repository.IsActiveUserAsync(
                connector.DestinationWorkflowUserId.Value, routeId, workflowAlias, cancellationToken)
                .ConfigureAwait(false);
            return active
                ? new(WorkflowSuccessorDestinationStatus.Ready, connector.DestinationWorkflowUserId, null)
                : new(WorkflowSuccessorDestinationStatus.Inactive, null, null);
        }

        if (connector.Rules.ValidatesBalancing == true)
        {
            return new(WorkflowSuccessorDestinationStatus.BalancingDeferred, null, null);
        }

        var groups = await repository.FindActiveGroupsAsync(
            routeId, connector.DestinationActivityId, workflowAlias, cancellationToken)
            .ConfigureAwait(false);
        return groups.Count switch
        {
            0 => Missing(),
            1 => new(WorkflowSuccessorDestinationStatus.Ready, null, groups[0].GroupId),
            _ => new(WorkflowSuccessorDestinationStatus.Ambiguous, null, null)
        };
    }

    private static WorkflowSuccessorDestinationResult Missing() =>
        new(WorkflowSuccessorDestinationStatus.Missing, null, null);
}
