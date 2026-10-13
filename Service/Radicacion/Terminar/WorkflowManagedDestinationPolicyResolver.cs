using System.Globalization;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;
using MiApp.Services.Service.Workflow.Terminar;

namespace MiApp.Services.Service.Radicacion.Terminar;

public sealed class WorkflowManagedDestinationPolicyResolver(
    IWorkflowManagedDestinationResolver destinationResolver,
    IManagedDestinationPreviewTokenService tokenService)
    : IWorkflowManagedDestinationPolicyResolver
{
    public const string CurrentPolicyVersion = "1.0";

    public async Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request,
        WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(task);

        var resolution = await destinationResolver.ResolveAsync(
            new WorkflowManagedDestinationRequest(
                request.IdEstadoRadicado,
                task.TaskId,
                task.StateId,
                identity.ManagementUserId,
                identity.WorkflowUserId,
                task.RouteId,
                task.ActivityId,
                task.FlowId > 0 ? task.FlowId : null,
                task.FlowId > 0 ? task.FlowActivityId : null,
                request.IdPlantilla,
                request.DefaultRadicacionAlias!,
                identity.WorkflowAlias,
                CurrentPolicyVersion),
            cancellationToken).ConfigureAwait(false);

        if (!resolution.IsReady)
        {
            return new WorkflowTerminationPolicyResolution
            {
                Success = false,
                ErrorCode = RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable
            };
        }

        var taskId = task.TaskId.ToString(CultureInfo.InvariantCulture);
        return new WorkflowTerminationPolicyResolution
        {
            Success = true,
            TaskId = taskId,
            TokenVersion = task.StateId,
            PolicyVersion = resolution.PolicyVersion,
            DestinationLabel = resolution.DestinationLabel,
            PreviewToken = tokenService.Issue(resolution),
            CommandUri = $"/api/workflow/tareas/{taskId}/terminaciones"
        };
    }
}
