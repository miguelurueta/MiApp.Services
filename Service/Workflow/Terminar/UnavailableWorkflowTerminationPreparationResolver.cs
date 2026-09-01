using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

/// <summary>
/// Explicit fail-closed composition adapter used until an approved server-side
/// reader can reconstruct task ownership, effective route, successor and any
/// Radicacion plan. It deliberately does not infer those facts from HTTP or
/// legacy code, and therefore cannot start a transaction or mutate data.
/// </summary>
public sealed class UnavailableWorkflowTerminationPreparationResolver
    : IWorkflowTerminationPreparationResolver
{
    private static readonly TrustedWorkflowTerminationPreparation Unavailable = new(
        WorkflowTerminationPreparationStatus.PreparationUnavailable,
        WorkflowAlias: string.Empty,
        RadicacionAlias: null,
        RequiresRadicacionUpdate: false,
        ConnectorContext: new TransitionResolutionContext(0, 0, 0, 0, null, null, null, null),
        ManagedConnectorId: 0,
        IsManagedDestinationPreviewValid: false,
        Successor: null,
        RadicacionTransition: null,
        SatisfiedRequirements: new HashSet<string>(StringComparer.Ordinal));

    public Task<TrustedWorkflowTerminationPreparation> ResolveAsync(
        CompleteWorkflowTaskCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Unavailable);
    }
}
