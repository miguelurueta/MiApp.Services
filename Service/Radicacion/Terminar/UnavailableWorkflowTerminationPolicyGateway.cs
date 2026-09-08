using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Terminar;

/// <summary>
/// Puente temporal, seguro por defecto, mientras Workflow/Terminar no aporte su implementación.
/// No resuelve destinos, conectores ni URLs ejecutables.
/// </summary>
public sealed class UnavailableWorkflowTerminationPolicyGateway : IWorkflowTerminationPolicyGateway
{
    public Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var code = request.Mode == RadicationCompletionMode.WorkflowManagedDestination
            ? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable
            : RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive;

        return Task.FromResult(new WorkflowTerminationPolicyResolution
        {
            Success = false,
            ErrorCode = code
        });
    }
}
