using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Terminar;

/// <summary>
/// Puente temporal, seguro por defecto, mientras Workflow/Terminar no aporte su implementación.
/// No resuelve destinos, conectores ni URLs ejecutables.
/// </summary>
public sealed class UnavailableWorkflowTerminationPolicyGateway : IWorkflowTerminationPolicyGateway
{
    /// <summary>Conserva el rechazo seguro de una capacidad Workflow no configurada.</summary>
    /// <param name="request">Contexto confiable que determina el código público compatible.</param>
    /// <param name="cancellationToken">Cancelación que se propaga sin convertirla en error técnico.</param>
    /// <returns>Rechazo histórico con motivo tipado de capacidad no disponible.</returns>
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
            ErrorCode = code,
            Diagnostic = new(RadicationCompletionPolicyFailure.GatewayUnavailable)
        });
    }
}
