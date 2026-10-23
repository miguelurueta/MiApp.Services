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
    IWorkflowDocumentRequirementEvaluator requirementEvaluator,
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowManagedDestinationResolver? managedDestinationResolver = null,
    IManagedDestinationPreviewTokenService? managedDestinationTokenService = null,
    IWorkflowRadicacionPreparationRepository? radicacionPreparationRepository = null)
    : IWorkflowTerminationPreparationResolver
{
    public async Task<TrustedWorkflowTerminationPreparation> ResolveAsync(
        CompleteWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();
        var workflowAlias = currentUser.GetClaimValue("defaulaliaswf")?.Trim();
        if (string.IsNullOrWhiteSpace(workflowAlias)) return Unavailable();

        WorkflowPreviewIdentity? identity = null;
        if (!command.HasManagedDestinationSelection)
        {
            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized || authorization.Identity is null)
                return Failure(authorization.Status switch
                {
                    WorkflowPreviewAuthorizationStatus.Denied => WorkflowTerminationPreparationStatus.AccessDenied,
                    WorkflowPreviewAuthorizationStatus.UnexpectedFailure => WorkflowTerminationPreparationStatus.UnexpectedFailure,
                    _ => WorkflowTerminationPreparationStatus.ConfigurationIncomplete
                }) with { Diagnostic = authorization.Diagnostic };
            identity = authorization.Identity;
            if (identity.WorkflowUserId != command.WorkflowUserId)
                return Failure(WorkflowTerminationPreparationStatus.AccessDenied);
            workflowAlias = identity.WorkflowAlias;
        }
        var tasks = command.HasManagedDestinationSelection
            ? await taskRepository.FindActiveAsync(command.TaskId, workflowAlias, cancellationToken)
                .ConfigureAwait(false)
            : await taskRepository.FindSelectedActiveAsync(command.TaskId, workflowAlias, cancellationToken)
                .ConfigureAwait(false);
        if (tasks.Count == 0) return Failure(WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive, workflowAlias);
        if (tasks.Count != 1) return command.HasManagedDestinationSelection
            ? Unavailable() : Failure(WorkflowTerminationPreparationStatus.ConfigurationIncomplete);
        var task = tasks[0];
        var effectiveWorkflowUserId = ResolveEffectiveWorkflowUserId(task);
        if (effectiveWorkflowUserId is null || effectiveWorkflowUserId.Value != command.WorkflowUserId)
            return Failure(WorkflowTerminationPreparationStatus.AccessDenied);
        if (task.StateId != command.TokenVersion) return Failure(command.HasManagedDestinationSelection
            ? WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive
            : WorkflowTerminationPreparationStatus.ConcurrencyConflict, workflowAlias);
        if (command.HasManagedDestinationSelection)
        {
            return await ResolveManagedAsync(
                command, task, effectiveWorkflowUserId.Value, workflowAlias, cancellationToken)
                .ConfigureAwait(false);
        }
        if (!command.HasManualSelection || command.ConnectorId is not > 0) return Unavailable();

        var context = new TransitionResolutionContext(
            task.TaskId, effectiveWorkflowUserId.Value, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowActivityId : null,
            task.FlowId > 0 ? task.FlowId : null,
            identity!.WorkflowGroupId, workflowAlias) { StateId = task.StateId, RouteName = task.RouteName };
        var selection = await connectorResolver.ResolveSelectionAsync(context, cancellationToken).ConfigureAwait(false);
        if (selection.Status != TransitionConnectorSelectionStatus.Success)
            return Failure(selection.Status switch
            {
                TransitionConnectorSelectionStatus.AccessDenied => WorkflowTerminationPreparationStatus.AccessDenied,
                TransitionConnectorSelectionStatus.TaskNotFoundOrInactive => WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive,
                TransitionConnectorSelectionStatus.ConcurrencyConflict => WorkflowTerminationPreparationStatus.ConcurrencyConflict,
                TransitionConnectorSelectionStatus.ConfigurationIncomplete => WorkflowTerminationPreparationStatus.ConfigurationIncomplete,
                _ => WorkflowTerminationPreparationStatus.UnexpectedFailure
            }, workflowAlias) with { Diagnostic = selection.Diagnostic };
        var connectors = selection.Connectors;
        var matches = connectors.Where(value => value.Id == command.ConnectorId.Value).Take(2).ToArray();
        if (matches.Length != 1 || !matches[0].PermissionEffective)
            return Failure(WorkflowTerminationPreparationStatus.ConnectorUnavailable, workflowAlias);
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
            if (!finalRequirementResult.Allowed) return RequirementFailure(finalRequirementResult, workflowAlias);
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
        if (!requirementResult.Allowed) return RequirementFailure(requirementResult, workflowAlias);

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
            false,
            successor,
            null,
            requirementResult.SatisfiedRequirements)
        {
            UsesVirtualDestinationPolicy = usesVirtualDestination,
            EmailNotificationEnabled = connector.Rules.EmailNotificationEnabled
        };
    }

    private async Task<TrustedWorkflowTerminationPreparation> ResolveManagedAsync(
        CompleteWorkflowTaskCommand command,
        WorkflowTerminationPreparationTask task,
        int effectiveWorkflowUserId,
        string workflowAlias,
        CancellationToken cancellationToken)
    {
        if (managedDestinationResolver is null
            || managedDestinationTokenService is null
            || radicacionPreparationRepository is null)
            return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable, workflowAlias);

        var managementUserValue = currentUser.GetClaimValue("usuarioid")?.Trim();
        var radicacionAlias = currentUser.GetClaimValue("defaulalias")?.Trim();
        if (!int.TryParse(managementUserValue, out var managementUserId)
            || managementUserId <= 0
            || string.IsNullOrWhiteSpace(radicacionAlias))
            return Failure(WorkflowTerminationPreparationStatus.AccessDenied, workflowAlias);

        var token = managedDestinationTokenService.Validate(command.ManagedDestinationPreviewToken!);
        var payload = token.Payload;
        if (!token.IsValid || payload is null
            || payload.TaskId != command.TaskId
            || payload.TokenVersion != command.TokenVersion
            || payload.ManagementActorId != managementUserId
            || payload.WorkflowActorId != effectiveWorkflowUserId
            || payload.RouteId != task.RouteId
            || payload.SourceActivityId != task.ActivityId
            || !string.Equals(payload.PolicyVersion, command.PolicyVersion, StringComparison.Ordinal))
            return Failure(WorkflowTerminationPreparationStatus.PreviewTokenInvalid, workflowAlias);

        var resolution = await managedDestinationResolver.ResolveAsync(
            new WorkflowManagedDestinationRequest(
                payload.RadicacionStateId,
                task.TaskId,
                task.StateId,
                managementUserId,
                effectiveWorkflowUserId,
                task.RouteId,
                task.ActivityId,
                task.FlowId > 0 ? task.FlowId : null,
                task.FlowId > 0 ? task.FlowActivityId : null,
                payload.TemplateId,
                radicacionAlias,
                workflowAlias,
                payload.PolicyVersion),
            cancellationToken).ConfigureAwait(false);
        if (!resolution.IsReady)
            return Failure(MapManagedFailure(resolution.Status), workflowAlias);
        if (resolution.Fingerprint != payload.Fingerprint
            || resolution.ResponseId != payload.ResponseId
            || resolution.DestinationWorkflowUserId != payload.DestinationWorkflowUserId
            || resolution.DestinationWorkflowGroupId != payload.DestinationWorkflowGroupId
            || resolution.DestinationActivityId != payload.DestinationActivityId)
            return Failure(WorkflowTerminationPreparationStatus.PreviewTokenInvalid, workflowAlias);

        var radicacion = await radicacionPreparationRepository.ResolveAsync(
            required: true,
            workflowTaskId: task.TaskId,
            expectedState: 0,
            targetState: 2,
            radicacionAlias,
            cancellationToken).ConfigureAwait(false);
        if (radicacion.Status != WorkflowRadicacionPreparationStatus.Ready
            || radicacion.Transition is null
            || radicacion.Transition.RadicacionStateId != payload.RadicacionStateId)
            return Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable, workflowAlias);

        var plan = resolution.SuccessorPlan!;
        var successor = new TrustedWorkflowSuccessorInstruction(
            plan.RouteId,
            plan.ActivityId,
            plan.WorkflowUserId,
            plan.FlowId,
            plan.FlowActivityId,
            plan.FlowWorkflowUserId,
            task.RecoveryState,
            plan.RadicacionActivityState,
            task.StatePriority,
            task.DataExtensionId);
        var context = new TransitionResolutionContext(
            task.TaskId, effectiveWorkflowUserId, task.RouteId, task.ActivityId,
            task.FlowId > 0 ? task.FlowActivityId : null,
            task.FlowId > 0 ? task.FlowId : null,
            null, workflowAlias);

        var transition = radicacion.Transition with
        {
            ResponseId = resolution.ResponseId,
            WorkflowRouteId = resolution.RouteId,
            BindLegacyResponse = resolution.ResponseRequiresBinding
        };

        return new TrustedWorkflowTerminationPreparation(
            WorkflowTerminationPreparationStatus.Ready,
            workflowAlias,
            radicacionAlias,
            true,
            context,
            true,
            successor,
            transition,
            new HashSet<string>(StringComparer.Ordinal))
        {
            Kind = WorkflowTerminationPreparationKind.ManagedDestination,
            ManagedDestinationPlan = plan,
            EmailNotificationEnabled = false
        };
    }

    private static TrustedWorkflowTerminationPreparation DestinationFailure(
        WorkflowSuccessorDestinationStatus status) =>
        status == WorkflowSuccessorDestinationStatus.BalancingDeferred
            ? Failure(WorkflowTerminationPreparationStatus.DeferredOperation)
            : Failure(WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable);

    private static WorkflowTerminationPreparationStatus MapManagedFailure(
        WorkflowManagedDestinationStatus status) => status switch
        {
            WorkflowManagedDestinationStatus.ResponseRequired or
            WorkflowManagedDestinationStatus.ResponseAmbiguous or
            WorkflowManagedDestinationStatus.ResponseOwnershipMismatch =>
                WorkflowTerminationPreparationStatus.ResponseRequired,
            WorkflowManagedDestinationStatus.ResponseIncomplete =>
                WorkflowTerminationPreparationStatus.ResponseIncomplete,
            WorkflowManagedDestinationStatus.ApprovalPending =>
                WorkflowTerminationPreparationStatus.ResponseApprovalPending,
            _ => WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable
        };

    private static TrustedWorkflowTerminationPreparation RequirementFailure(
        WorkflowDocumentRequirementEvaluationResult result, string alias)
    {
        var configuration = result.Violations.Any(v => v.Code == "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE");
        var unsatisfied = result.Violations.Any(v => v.Code == "WORKFLOW_RULE_VALIDATION_FAILED");
        var relevant = result.Violations.OrderBy(v => v.Rule, StringComparer.Ordinal)
            .FirstOrDefault(v => v.Code == (configuration ? "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE" : "WORKFLOW_RULE_VALIDATION_FAILED"));
        var cause = relevant is not null && result.FailureCauses.TryGetValue(relevant.Rule, out var reason)
            ? reason : !configuration && unsatisfied ? WorkflowFailureCause.Unsatisfied : WorkflowFailureCause.InvalidEvaluation;
        return Failure(configuration || !unsatisfied
            ? WorkflowTerminationPreparationStatus.ConfigurationIncomplete
            : WorkflowTerminationPreparationStatus.RuleValidationFailed, alias) with
        {
            RuleViolations = result.Violations.ToArray(),
            Diagnostic = new(WorkflowFailureOperation.EvaluateDocumentRequirements, cause)
        };
    }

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
