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

    public async Task<WorkflowManagedDestinationResolution> ResolveAsync(
        WorkflowManagedDestinationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsValid(request)) return Failure(WorkflowManagedDestinationStatus.InvalidConfiguration);

        var radicacion = await repository.ResolveRadicacionAsync(
            request.RadicacionStateId,
            request.TaskId,
            request.TemplateId,
            request.RadicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (!radicacion.IsReady)
            return Failure(MapRadicacion(radicacion.Status));
        var radicacionRow = radicacion.Value!;

        var response = await repository.ResolveResponseAsync(
            request.TaskId,
            radicacionRow.Radicado,
            request.RadicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (!response.IsReady)
            return Failure(response.Status == WorkflowManagedRepositoryStatus.Ambiguous
                ? WorkflowManagedDestinationStatus.ResponseAmbiguous
                : WorkflowManagedDestinationStatus.ResponseRequired);
        var responseRow = response.Value!;
        if ((responseRow.WorkflowTaskId > 0 && responseRow.WorkflowTaskId != request.TaskId)
            || (responseRow.WorkflowRouteId > 0 && responseRow.WorkflowRouteId != request.RouteId)
            || !string.Equals(responseRow.Radicado, radicacionRow.Radicado, StringComparison.Ordinal))
            return Failure(WorkflowManagedDestinationStatus.ResponseOwnershipMismatch);

        var actorOwnsResponse = responseRow.InternalResponsibleId == request.ManagementUserId;
        var responseStatus = responseEvaluator.Evaluate(
            responseRow,
            new WorkflowManagedResponseRequirements(
                RequiresConfirmation: actorOwnsResponse,
                RequiresResponseRadicado: true,
                RequiresDocument: responseRow.ResponseDocumentTypeId > 0,
                RequiresPhysicalShipping: IsPhysical(responseRow.DeliveryMethod)));
        if (responseStatus != WorkflowManagedDestinationStatus.Ready)
            return Failure(responseStatus);

        var pendingApproval = actorOwnsResponse
            && await repository.HasPendingApprovalAsync(
                responseRow.ResponseId,
                request.RadicacionAlias,
                cancellationToken).ConfigureAwait(false);
        if (pendingApproval) return Failure(WorkflowManagedDestinationStatus.ApprovalPending);

        var destination = await repository.ResolveDestinationAsync(
            responseRow.InternalResponsibleId,
            request.RouteId,
            request.RadicacionAlias,
            request.WorkflowAlias,
            cancellationToken).ConfigureAwait(false);
        if (!destination.IsReady)
            return Failure(destination.Status == WorkflowManagedRepositoryStatus.InvalidConfiguration
                ? WorkflowManagedDestinationStatus.InvalidConfiguration
                : WorkflowManagedDestinationStatus.DestinationUnavailable);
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

    private static WorkflowManagedDestinationResolution Failure(
        WorkflowManagedDestinationStatus status) => new() { Status = status };
}
