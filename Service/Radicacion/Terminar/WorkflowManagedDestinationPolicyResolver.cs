using MiApp.Services.Service.Workflow.Terminar;
using System.Globalization;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Terminar;

/// <summary>Adapta la preparación gestionada a la política de Radicación sin perder condiciones de rechazo.</summary>
/// <param name="destinationResolver">Resolvedor compartido con las reglas vigentes de respuesta y destino.</param>
/// <param name="tokenService">Emisión del preview protegido existente, sin cambiar TTL ni contenido.</param>
public sealed class WorkflowManagedDestinationPolicyResolver(
    IWorkflowManagedDestinationResolver destinationResolver,
    IManagedDestinationPreviewTokenService tokenService) : IWorkflowManagedDestinationPolicyResolver
{
    public const string CurrentPolicyVersion = "1.0";

    /// <summary>Conserva estados no preparados y adapta únicamente un destino gestionado completo.</summary>
    /// <param name="request">Contexto autorizado de la política.</param>
    /// <param name="identity">Identidad Workflow ya validada.</param>
    /// <param name="task">Estado de tarea activo y propio.</param>
    /// <param name="cancellationToken">Cancelación propagada al resolvedor compartido.</param>
    /// <returns>Política gestionada vigente o rechazo histórico con motivo interno conservado.</returns>
    public async Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request, WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(task);
        var resolution = await destinationResolver.ResolveAsync(new WorkflowManagedDestinationRequest(
            request.IdEstadoRadicado, task.TaskId, task.StateId,
            identity.ManagementUserId, identity.WorkflowUserId, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowId : null, task.FlowId > 0 ? task.FlowActivityId : null,
            request.IdPlantilla, request.DefaultRadicacionAlias!, identity.WorkflowAlias,
            CurrentPolicyVersion), cancellationToken).ConfigureAwait(false);

        if (!resolution.IsReady)
            return new WorkflowTerminationPolicyResolution
            {
                Success = false,
                ErrorCode = RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable,
                Diagnostic = DescribirRechazoGestionado(resolution)
            };

        var taskId = task.TaskId.ToString(CultureInfo.InvariantCulture);
        return new WorkflowTerminationPolicyResolution
        {
            Success = true, TaskId = taskId, TokenVersion = task.StateId,
            PolicyVersion = resolution.PolicyVersion, DestinationLabel = resolution.DestinationLabel,
            PreviewToken = tokenService.Issue(resolution),
            CommandUri = $"/api/workflow/tareas/{taskId}/terminaciones"
        };
    }

    /// <summary>Traduce las condiciones observadas sin cambiar la decisión del resolvedor compartido.</summary>
    /// <param name="resolution">Resultado no preparado, con su distinción de lectura cuando está disponible.</param>
    /// <returns>Motivo tipado sin valores de respuesta, destino ni identidades.</returns>
    private static RadicationCompletionPolicyDiagnostic DescribirRechazoGestionado(
        WorkflowManagedDestinationResolution resolution)
    {
        var reason = resolution.Status switch
        {
            WorkflowManagedDestinationStatus.ResponseRequired => RadicationCompletionPolicyFailure.ManagedResponseRequired,
            WorkflowManagedDestinationStatus.ResponseAmbiguous => RadicationCompletionPolicyFailure.ManagedResponseAmbiguous,
            WorkflowManagedDestinationStatus.ResponseOwnershipMismatch => RadicationCompletionPolicyFailure.ManagedResponseMismatch,
            WorkflowManagedDestinationStatus.ResponseIncomplete => RadicationCompletionPolicyFailure.ManagedResponseIncomplete,
            WorkflowManagedDestinationStatus.ApprovalPending => RadicationCompletionPolicyFailure.ManagedApprovalPending,
            WorkflowManagedDestinationStatus.RadicacionUnavailable => RadicationCompletionPolicyFailure.RadicationWorkflowLinkInvalid,
            WorkflowManagedDestinationStatus.Ready => RadicationCompletionPolicyFailure.PolicyResultIncomplete,
            _ => resolution.Problem switch
            {
                WorkflowManagedDestinationProblem.RadicationInvalidConfiguration => RadicationCompletionPolicyFailure.RadicationWorkflowLinkInvalid,
                WorkflowManagedDestinationProblem.DestinationMissing => RadicationCompletionPolicyFailure.ManagedDestinationMissing,
                WorkflowManagedDestinationProblem.DestinationAmbiguous => RadicationCompletionPolicyFailure.ManagedDestinationAmbiguous,
                _ => RadicationCompletionPolicyFailure.ManagedDestinationInvalid
            }
        };
        var cause = resolution.Problem switch
        {
            WorkflowManagedDestinationProblem.RadicationMissing => WorkflowFailureCause.RadicacionLinkMissing,
            WorkflowManagedDestinationProblem.RadicationAmbiguous => WorkflowFailureCause.RadicacionLinkAmbiguous,
            _ => WorkflowFailureCause.Unknown
        };
        return new(reason, cause == WorkflowFailureCause.Unknown ? null
            : new WorkflowTerminationDiagnostic(WorkflowFailureOperation.ReadRadicacion, cause));
    }
}
