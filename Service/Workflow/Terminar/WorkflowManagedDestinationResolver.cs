using System.Text.RegularExpressions;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public interface IWorkflowManagedDestinationResolver
{
    Task<WorkflowManagedDestinationResolution> ResolveAsync(
        WorkflowManagedDestinationRequest request,
        CancellationToken cancellationToken);
}

/// <summary>Prepara el destino con reglas vigentes y conserva las distinciones observadas en lecturas fallidas.</summary>
/// <param name="repository">Lecturas autorizadas de vínculo, respuesta y destino.</param>
/// <param name="responseEvaluator">Evaluador vigente de completitud y aprobación de respuesta.</param>
/// <param name="fingerprint">Huella existente para revalidar la intención gestionada.</param>
public sealed class WorkflowManagedDestinationResolver(
    IWorkflowManagedDestinationRepository repository,
    IWorkflowManagedResponseEvaluator responseEvaluator,
    IWorkflowManagedDestinationFingerprint fingerprint)
    : IWorkflowManagedDestinationResolver
{
    private static readonly Regex UnsafeLabelCharacters = new(
        "[\\p{C}<>]",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex RepeatedWhitespace = new(
        "\\s+",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>Resuelve la preparación gestionada sin escrituras y sin cambiar los estados ni sus reglas.</summary>
    /// <param name="request">Contexto calculado en servidor para preparar el destino.</param>
    /// <param name="cancellationToken">Cancelación que se propaga a todas las lecturas.</param>
    /// <returns>Plan completo o estado no preparado con distinción de lectura conservada.</returns>
    public async Task<WorkflowManagedDestinationResolution> ResolveAsync(
        WorkflowManagedDestinationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValid(request)) return CrearRechazoDestino(WorkflowManagedDestinationStatus.InvalidConfiguration);

        var radicacion = await repository.ResolveRadicacionAsync(
            request.RadicacionStateId,
            request.TaskId,
            request.TemplateId,
            request.RadicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (!radicacion.IsReady)
            return CrearRechazoDestino(MapRadicacion(radicacion.Status), radicacion.Status switch
            {
                WorkflowManagedRepositoryStatus.Ambiguous => WorkflowManagedDestinationProblem.RadicationAmbiguous,
                WorkflowManagedRepositoryStatus.InvalidConfiguration => WorkflowManagedDestinationProblem.RadicationInvalidConfiguration,
                _ => WorkflowManagedDestinationProblem.RadicationMissing
            });
        var radicacionRow = radicacion.Value!;

        var response = await repository.ResolveResponseAsync(
            request.TaskId,
            radicacionRow.Radicado,
            request.RadicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (!response.IsReady)
            return CrearRechazoDestino(response.Status == WorkflowManagedRepositoryStatus.Ambiguous
                ? WorkflowManagedDestinationStatus.ResponseAmbiguous
                : WorkflowManagedDestinationStatus.ResponseRequired);
        var responseRow = response.Value!;
        if ((responseRow.WorkflowTaskId > 0 && responseRow.WorkflowTaskId != request.TaskId)
            || (responseRow.WorkflowRouteId > 0 && responseRow.WorkflowRouteId != request.RouteId)
            || !string.Equals(responseRow.Radicado, radicacionRow.Radicado, StringComparison.Ordinal))
            return CrearRechazoDestino(WorkflowManagedDestinationStatus.ResponseOwnershipMismatch);

        var actorOwnsResponse = responseRow.InternalResponsibleId == request.ManagementUserId;
        var responseStatus = responseEvaluator.Evaluate(
            responseRow,
            new WorkflowManagedResponseRequirements(
                RequiresConfirmation: actorOwnsResponse,
                RequiresResponseRadicado: true,
                RequiresDocument: responseRow.ResponseDocumentTypeId > 0,
                RequiresPhysicalShipping: IsPhysical(responseRow.DeliveryMethod)));
        if (responseStatus != WorkflowManagedDestinationStatus.Ready)
            return CrearRechazoDestino(responseStatus);

        var pendingApproval = actorOwnsResponse
            && await repository.HasPendingApprovalAsync(
                responseRow.ResponseId,
                request.RadicacionAlias,
                cancellationToken).ConfigureAwait(false);
        if (pendingApproval) return CrearRechazoDestino(WorkflowManagedDestinationStatus.ApprovalPending);

        var destination = await repository.ResolveDestinationAsync(
            responseRow.InternalResponsibleId,
            request.RouteId,
            request.RadicacionAlias,
            request.WorkflowAlias,
            cancellationToken).ConfigureAwait(false);
        if (!destination.IsReady)
            return CrearRechazoDestino(destination.Status == WorkflowManagedRepositoryStatus.InvalidConfiguration
                ? WorkflowManagedDestinationStatus.InvalidConfiguration
                : WorkflowManagedDestinationStatus.DestinationUnavailable, destination.Status switch
            {
                WorkflowManagedRepositoryStatus.Ambiguous => WorkflowManagedDestinationProblem.DestinationAmbiguous,
                WorkflowManagedRepositoryStatus.InvalidConfiguration => WorkflowManagedDestinationProblem.DestinationInvalidConfiguration,
                _ => WorkflowManagedDestinationProblem.DestinationMissing
            });
        var destinationRow = destination.Value!;
        var flowId = request.FlowId.GetValueOrDefault();
        var plan = new ManagedDestinationSuccessorPlan(
            request.RouteId,
            destinationRow.ActivityId,
            destinationRow.WorkflowUserId,
            destinationRow.WorkflowGroupId,
            flowId,
            flowId > 0 ? request.FlowActivityId.GetValueOrDefault() : 0,
            flowId > 0 ? destinationRow.WorkflowUserId : 0);
        var resolution = new WorkflowManagedDestinationResolution
        {
            Status = WorkflowManagedDestinationStatus.Ready,
            RadicacionStateId = request.RadicacionStateId,
            TaskId = request.TaskId,
            TokenVersion = request.TokenVersion,
            ManagementActorId = request.ManagementUserId,
            WorkflowActorId = request.WorkflowUserId,
            RouteId = request.RouteId,
            SourceActivityId = request.SourceActivityId,
            FlowId = request.FlowId,
            FlowActivityId = request.FlowActivityId,
            ResponseId = responseRow.ResponseId,
            ResponseRequiresBinding = responseRow.WorkflowTaskId <= 0 || responseRow.WorkflowRouteId <= 0,
            TemplateId = request.TemplateId,
            InternalResponsibleId = destinationRow.InternalResponsibleId,
            DestinationWorkflowUserId = destinationRow.WorkflowUserId,
            DestinationWorkflowGroupId = destinationRow.WorkflowGroupId,
            DestinationActivityId = destinationRow.ActivityId,
            DestinationLabel = SafeLabel(destinationRow.WorkflowUserName, destinationRow.ActivityName),
            PolicyVersion = request.PolicyVersion,
            SuccessorPlan = plan
        };
        return resolution with
        {
            Fingerprint = fingerprint.Compute(new(
                resolution,
                responseRow.ResponseDate,
                responseRow.ResponseState,
                responseRow.ApprovalState,
                responseRow.ApprovalDate,
                pendingApproval))
        };
    }

    private static bool IsValid(WorkflowManagedDestinationRequest value) =>
        value.RadicacionStateId > 0
        && value.TaskId > 0
        && value.TokenVersion > 0
        && value.ManagementUserId > 0
        && value.WorkflowUserId > 0
        && value.RouteId > 0
        && value.SourceActivityId > 0
        && value.TemplateId > 0
        && !string.IsNullOrWhiteSpace(value.RadicacionAlias)
        && !string.IsNullOrWhiteSpace(value.WorkflowAlias)
        && !string.IsNullOrWhiteSpace(value.PolicyVersion);

    private static bool IsPhysical(string? deliveryMethod) =>
        string.Equals(deliveryMethod?.Trim(), "FISICO", StringComparison.OrdinalIgnoreCase)
        || string.Equals(deliveryMethod?.Trim(), "FÍSICO", StringComparison.OrdinalIgnoreCase);

    private static string SafeLabel(string userName, string activityName)
    {
        var value = RepeatedWhitespace.Replace(
            UnsafeLabelCharacters.Replace($"{userName} - {activityName}", string.Empty), " ").Trim();
        return value.Length <= 120 ? value : value[..120].TrimEnd();
    }

    private static WorkflowManagedDestinationStatus MapRadicacion(
        WorkflowManagedRepositoryStatus status) => status == WorkflowManagedRepositoryStatus.InvalidConfiguration
        ? WorkflowManagedDestinationStatus.InvalidConfiguration
        : WorkflowManagedDestinationStatus.RadicacionUnavailable;

    /// <summary>Conserva el estado histórico y añade la condición observada sin datos ni efectos de negocio.</summary>
    /// <param name="status">Estado vigente que conserva su significado y reglas.</param>
    /// <param name="problem">Distinción de lectura disponible antes del remapeo.</param>
    /// <returns>Resultado no preparado sin modificar el contrato de éxito.</returns>
    private static WorkflowManagedDestinationResolution CrearRechazoDestino(
        WorkflowManagedDestinationStatus status, WorkflowManagedDestinationProblem problem = WorkflowManagedDestinationProblem.None) =>
        new() { Status = status, Problem = problem };
}
