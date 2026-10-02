using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.Workflow.Terminar;

/// <summary>
/// Builds the trusted Normal-transition plan entirely from claims and current
/// persistence. Unsupported or incomplete policy data fails before the UoW.
/// </summary>
public sealed class WorkflowTerminationPreparationResolver(
    ICurrentUserService currentUser,
    IWorkflowTerminationPreparationTaskRepository taskRepository,
    ITransitionConnectorResolver connectorResolver,
    IWorkflowActivityMetadataRepository activityMetadataRepository,
    IWorkflowActivityDestinationPolicyResolver activityPolicyResolver,
    IWorkflowSuccessorDestinationResolver destinationResolver,
    IWorkflowVirtualDestinationRepository virtualDestinationRepository,
    IWorkflowDocumentRequirementEvaluator requirementEvaluator)
    : IWorkflowTerminationPreparationResolver
{
    public async Task<TrustedWorkflowTerminationPreparation> ResolveAsync(
        CompleteWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        var workflowAlias = currentUser.GetClaimValue("defaulaliaswf")?.Trim();
        if (string.IsNullOrWhiteSpace(workflowAlias)) return Unavailable();

        var tasks = await taskRepository.FindSelectedActiveAsync(command.TaskId, workflowAlias, cancellationToken)
            .ConfigureAwait(false);
        if (tasks.Count == 0) return Failure(WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive, workflowAlias);
        if (tasks.Count != 1) return Unavailable();
        var task = tasks[0];
        var effectiveWorkflowUserId = ResolveEffectiveWorkflowUserId(task);
        if (effectiveWorkflowUserId is null || effectiveWorkflowUserId.Value != command.WorkflowUserId)
            return Failure(WorkflowTerminationPreparationStatus.AccessDenied);
        if (task.StateId != command.TokenVersion) return Failure(WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive, workflowAlias);
        if (!command.HasManualSelection || command.ConnectorId is not > 0) return Unavailable();

        var context = new TransitionResolutionContext(
            task.TaskId, effectiveWorkflowUserId.Value, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowActivityId : null,
            task.FlowId > 0 ? task.FlowId : null,
            null, workflowAlias);
        var connectors = await connectorResolver.ResolveAsync(context, cancellationToken).ConfigureAwait(false);
        var matches = connectors.Where(value => value.Id == command.ConnectorId.Value).Take(2).ToArray();
        if (matches.Length != 1 || !matches[0].PermissionEffective) return Unavailable();
        var connector = matches[0];

        var finalActivity = await activityMetadataRepository.ResolveFinalByRouteAsync(
            task.RouteId, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (finalActivity.Status == WorkflowFinalActivityResolutionStatus.Missing)
            return Failure(WorkflowTerminationPreparationStatus.FinalActivityMissing, workflowAlias);
        if (finalActivity.Status == WorkflowFinalActivityResolutionStatus.Ambiguous)
            return Failure(WorkflowTerminationPreparationStatus.FinalActivityAmbiguous, workflowAlias);

        var operation = connector.DestinationActivityId == finalActivity.Activity!.ActivityId
            ? WorkflowTransitionOperation.Final
            : WorkflowTransitionOperation.Normal;

        if (operation == WorkflowTransitionOperation.Final)
        {
            var finalRequirementResult = await requirementEvaluator.EvaluateAsync(
                connector,
                new WorkflowDocumentRequirementContext(
                    task.TaskId, command.WorkflowUserId, connector.Id,
                    connector.DestinationActivityId, connector.Source),
                cancellationToken).ConfigureAwait(false);
            if (!finalRequirementResult.Allowed) return Unavailable();
            if (task.RadicacionActivityState != 0) return Unavailable();

            var finalState = new TrustedWorkflowStateInstruction(
                task.RouteId,
                finalActivity.Activity.ActivityId,
                WorkflowUserId: null,
                FlowId: 0,
                FlowActivityId: 0,
                FlowWorkflowUserId: 0,
                RecoveryState: 0,
                RadicacionActivityState: 0,
                StatePriority: 0,
                DataExtensionId: task.DataExtensionId)
            {
                Operation = WorkflowTransitionOperation.Final
            };

            return new TrustedWorkflowTerminationPreparation(
                WorkflowTerminationPreparationStatus.Ready,
                workflowAlias,
                null,
                false,
                context,
                0,
                false,
                null,
                null,
                finalRequirementResult.SatisfiedRequirements)
            {
                Operation = WorkflowTransitionOperation.Final,
                StateInstruction = finalState,
                EmailNotificationEnabled = connector.Rules.EmailNotificationEnabled
            };
        }

        var policy = await activityPolicyResolver.ResolveAsync(
            connector.DestinationActivityId, workflowAlias, cancellationToken).ConfigureAwait(false);
        if (policy is null) return Unavailable();
        WorkflowSuccessorDestinationResult destination;
        var usesVirtualDestination = policy.DestinationPolicy != WorkflowNormalDestinationPolicy.Ordinary;
        if (usesVirtualDestination)
        {
            var radicacionAlias = currentUser.GetClaimValue("defaulalias")?.Trim();
            if (string.IsNullOrWhiteSpace(radicacionAlias)) return Unavailable();
            var kind = policy.DestinationPolicy == WorkflowNormalDestinationPolicy.ResponsibleUser
                ? WorkflowVirtualDestinationKind.ResponsibleUser
                : WorkflowVirtualDestinationKind.FilingResponsibleUser;
            var resolved = await virtualDestinationRepository.ResolveAsync(
                kind, task.TaskId, task.RouteId, workflowAlias, radicacionAlias, cancellationToken)
                .ConfigureAwait(false);
            if (!resolved.IsReady)
                return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable);
            destination = new WorkflowSuccessorDestinationResult(
                WorkflowSuccessorDestinationStatus.Ready,
                resolved.WorkflowUserId,
                null);
            if (task.FlowId <= 0)
            {
                connector = connector with { DestinationActivityId = resolved.ActivityId };
            }
        }
        else
        {
            destination = await destinationResolver.ResolveOrdinaryAsync(
                connector, task.RouteId, workflowAlias, cancellationToken).ConfigureAwait(false);
            if (!destination.IsReady) return DestinationFailure(destination.Status);
        }

        var requirementResult = await requirementEvaluator.EvaluateAsync(
            connector,
            new WorkflowDocumentRequirementContext(
                task.TaskId, command.WorkflowUserId, connector.Id,
                connector.DestinationActivityId, connector.Source),
            cancellationToken).ConfigureAwait(false);
        if (!requirementResult.Allowed) return Unavailable();

        // A non-zero persisted Radicacion marker proves that its policy is involved,
        // but it does not define expected/target states. Do not invent them.
        if (task.RadicacionActivityState != 0) return Unavailable();

        var successor = new TrustedWorkflowSuccessorInstruction(
            task.RouteId,
            connector.DestinationActivityId,
            destination.WorkflowUserId,
            task.FlowId,
            connector.DestinationFlowActivityId ?? 0,
            destination.WorkflowUserId ?? 0,
            task.RecoveryState,
            0,
            task.StatePriority,
            task.DataExtensionId)
        {
            WorkflowGroupId = destination.WorkflowGroupId
        };

        return new TrustedWorkflowTerminationPreparation(
            WorkflowTerminationPreparationStatus.Ready,
            workflowAlias,
            null,
            false,
            context,
            0,
            false,
            successor,
            null,
            requirementResult.SatisfiedRequirements)
        {
            UsesVirtualDestinationPolicy = usesVirtualDestination,
            EmailNotificationEnabled = connector.Rules.EmailNotificationEnabled
        };
    }

    private static TrustedWorkflowTerminationPreparation DestinationFailure(
        WorkflowSuccessorDestinationStatus status) =>
        status == WorkflowSuccessorDestinationStatus.BalancingDeferred
            ? Failure(WorkflowTerminationPreparationStatus.DeferredOperation)
            : Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable);

    private static TrustedWorkflowTerminationPreparation Unavailable() =>
        Failure(WorkflowTerminationPreparationStatus.PreparationUnavailable);

    private static TrustedWorkflowTerminationPreparation Failure(
        WorkflowTerminationPreparationStatus status,
        string workflowAlias = "") => new(
        status,
        workflowAlias,
        null,
        false,
        new TransitionResolutionContext(0, 0, 0, 0, null, null, null, null),
        0,
        false,
        null,
        null,
        new HashSet<string>(StringComparer.Ordinal));

    private static int? ResolveEffectiveWorkflowUserId(WorkflowTerminationPreparationTask task)
    {
        if (task.FlowId > 0 && task.FlowWorkflowUserId > 0)
        {
            if (task.WorkflowUserId is > 0 && task.WorkflowUserId.Value != task.FlowWorkflowUserId)
            {
                return null;
            }

            return task.FlowWorkflowUserId;
        }

        return task.WorkflowUserId is > 0 ? task.WorkflowUserId.Value : null;
    }
}
