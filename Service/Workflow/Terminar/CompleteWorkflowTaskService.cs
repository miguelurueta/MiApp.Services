using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowTerminationPreparationStatus
{
    Ready = 0,
    AccessDenied = 1,
    TaskNotFoundOrInactive = 2,
    DeferredOperation = 3,
    ManagedDestinationUnavailable = 4,
    PreparationUnavailable = 5
}

public enum CompleteWorkflowTaskServiceStatus
{
    Completed = 0,
    Replayed = 1,
    InvalidRequest = 2,
    AccessDenied = 3,
    TaskNotFoundOrInactive = 4,
    ConnectorUnavailable = 5,
    RuleValidationFailed = 6,
    DeferredOperation = 7,
    ManagedDestinationUnavailable = 8,
    AtomicityUnavailable = 9,
    ConcurrencyConflict = 10,
    IdempotencyConflict = 11,
    UnexpectedFailure = 12,
    PreparationUnavailable = 13
}

/// <summary>
/// Immutable server preparation used to execute one Normal transition. It is
/// built from authorization, effective route, connector policy and Radicacion
/// configuration; no field is populated directly from HTTP input.
/// </summary>
public sealed record TrustedWorkflowTerminationPreparation(
    WorkflowTerminationPreparationStatus Status,
    string WorkflowAlias,
    string? RadicacionAlias,
    bool RequiresRadicacionUpdate,
    TransitionResolutionContext ConnectorContext,
    long ManagedConnectorId,
    bool IsManagedDestinationPreviewValid,
    TrustedWorkflowSuccessorInstruction? Successor,
    TrustedRadicacionStateTransition? RadicacionTransition,
    IReadOnlySet<string> SatisfiedRequirements)
{
    public bool UsesVirtualDestinationPolicy { get; init; }
}

/// <summary>
/// Resolves server-owned authorization, effective aliases and destination plan
/// before any transaction begins. The concrete resolver is registered by the
/// API composition root; it must reject instead of guessing on uncertainty.
/// </summary>
public interface IWorkflowTerminationPreparationResolver
{
    Task<TrustedWorkflowTerminationPreparation> ResolveAsync(
        CompleteWorkflowTaskCommand command,
        CancellationToken cancellationToken);
}

public sealed record CompleteWorkflowTaskServiceResult(
    CompleteWorkflowTaskServiceStatus Status,
    CompleteWorkflowTaskResult? Result,
    IReadOnlyList<ConnectorRuleViolation> RuleViolations)
{
    public bool IsSuccess => Status is CompleteWorkflowTaskServiceStatus.Completed
        or CompleteWorkflowTaskServiceStatus.Replayed;

    public static CompleteWorkflowTaskServiceResult Failure(CompleteWorkflowTaskServiceStatus status) =>
        new(status, null, []);

    public static CompleteWorkflowTaskServiceResult RuleFailure(
        IReadOnlyList<ConnectorRuleViolation> violations) =>
        new(CompleteWorkflowTaskServiceStatus.RuleValidationFailed, null, violations);
}

public interface ICompleteWorkflowTaskService
{
    Task<CompleteWorkflowTaskServiceResult> CompleteAsync(
        CompleteWorkflowTaskCommand command,
        CancellationToken cancellationToken);
}

/// <summary>
/// Coordinates the Normal Workflow transition. Preconditions and topology are
/// resolved before writes; every mutation then uses one transaction scope.
/// </summary>
public sealed class CompleteWorkflowTaskService : ICompleteWorkflowTaskService
{
    private readonly IWorkflowTerminationPreparationResolver _preparationResolver;
    private readonly ITransitionConnectorResolver _connectorResolver;
    private readonly ITransitionRuleValidator _ruleValidator;
    private readonly IWorkflowAtomicTopologyGate _topologyGate;
    private readonly IWorkflowTransitionUnitOfWork _unitOfWork;
    private readonly IWorkflowIdempotencyRepository _idempotencyRepository;
    private readonly IWorkflowTaskTransitionRepository _taskRepository;
    private readonly IWorkflowSuccessorTaskRepository _successorRepository;
    private readonly IWorkflowRadicacionTransitionRepository _radicacionRepository;
    private readonly IWorkflowTerminationAuditRepository _auditRepository;

    public CompleteWorkflowTaskService(
        IWorkflowTerminationPreparationResolver preparationResolver,
        ITransitionConnectorResolver connectorResolver,
        ITransitionRuleValidator ruleValidator,
        IWorkflowAtomicTopologyGate topologyGate,
        IWorkflowTransitionUnitOfWork unitOfWork,
        IWorkflowIdempotencyRepository idempotencyRepository,
        IWorkflowTaskTransitionRepository taskRepository,
        IWorkflowSuccessorTaskRepository successorRepository,
        IWorkflowRadicacionTransitionRepository radicacionRepository,
        IWorkflowTerminationAuditRepository auditRepository)
    {
        _preparationResolver = preparationResolver;
        _connectorResolver = connectorResolver;
        _ruleValidator = ruleValidator;
        _topologyGate = topologyGate;
        _unitOfWork = unitOfWork;
        _idempotencyRepository = idempotencyRepository;
        _taskRepository = taskRepository;
        _successorRepository = successorRepository;
        _radicacionRepository = radicacionRepository;
        _auditRepository = auditRepository;
    }

    public async Task<CompleteWorkflowTaskServiceResult> CompleteAsync(
        CompleteWorkflowTaskCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        if (!HasValidServerBoundCommand(command))
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.InvalidRequest);
        }

        var preparation = await _preparationResolver.ResolveAsync(command, cancellationToken)
            .ConfigureAwait(false);
        var preparationFailure = ToServiceStatus(preparation.Status);
        if (preparationFailure.HasValue)
        {
            return CompleteWorkflowTaskServiceResult.Failure(preparationFailure.Value);
        }

        if (!IsUsablePreparation(preparation, command))
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.InvalidRequest);
        }

        var connectors = await _connectorResolver.ResolveAsync(preparation.ConnectorContext, cancellationToken)
            .ConfigureAwait(false);
        var connector = ResolveSelectedConnector(command, preparation, connectors);
        if (connector is null || !connector.PermissionEffective)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.ConnectorUnavailable);
        }

        var ruleResult = await _ruleValidator.ValidateAsync(
                connector,
                preparation.SatisfiedRequirements,
                cancellationToken)
            .ConfigureAwait(false);
        if (!ruleResult.Allowed)
        {
            return CompleteWorkflowTaskServiceResult.RuleFailure(ruleResult.Violations);
        }

        if (!MatchesTrustedSuccessorPlan(preparation, connector))
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.InvalidRequest);
        }

        var topologyResult = await _topologyGate.ResolveAsync(
                new TrustedWorkflowTopologyRequest(
                    preparation.WorkflowAlias,
                    preparation.RadicacionAlias,
                    preparation.RequiresRadicacionUpdate),
                cancellationToken)
            .ConfigureAwait(false);
        if (!topologyResult.IsEligible || topologyResult.Topology is null)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.AtomicityUnavailable);
        }

        try
        {
            return await _unitOfWork.ExecuteAsync(
                    topologyResult.Topology,
                    (scope, transactionCancellationToken) => ExecuteInTransactionAsync(
                        command,
                        preparation,
                        connector,
                        topologyResult.Topology,
                        scope,
                        transactionCancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (WorkflowTerminationExecutionException exception)
        {
            return CompleteWorkflowTaskServiceResult.Failure(exception.Status);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.UnexpectedFailure);
        }
    }

    private async Task<CompleteWorkflowTaskServiceResult> ExecuteInTransactionAsync(
        CompleteWorkflowTaskCommand command,
        TrustedWorkflowTerminationPreparation preparation,
        ResolvedTransitionConnector connector,
        WorkflowAtomicTopology topology,
        WorkflowTransitionScope scope,
        CancellationToken cancellationToken)
    {
        var reservation = await _idempotencyRepository.ReserveAsync(
                command.IdempotencyKey,
                command.PayloadHash,
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        if (reservation.Resolution == WorkflowIdempotencyResolution.Conflict)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.IdempotencyConflict);
        }

        if (reservation.Resolution == WorkflowIdempotencyResolution.Replay)
        {
            return new CompleteWorkflowTaskServiceResult(
                CompleteWorkflowTaskServiceStatus.Replayed,
                reservation.CanonicalResult,
                []);
        }

        var locked = await _taskRepository.LockActiveAsync(
                command.TaskId,
                command.TokenVersion,
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        if (locked.Resolution == WorkflowTaskLockResolution.NotFoundOrInactive)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.TaskNotFoundOrInactive);
        }

        if (locked.Resolution != WorkflowTaskLockResolution.Acquired || locked.Task is null)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.ConcurrencyConflict);
        }

        if (locked.Task.WorkflowUserId != command.WorkflowUserId)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.AccessDenied);
        }

        if (!MatchesLockedTask(preparation.ConnectorContext, locked.Task)
            || locked.Task.RouteId != preparation.Successor!.RouteId
            || preparation.Successor.ActivityId != connector.DestinationActivityId)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.ConcurrencyConflict);
        }

        var closeResult = await _taskRepository.CloseAsync(locked, scope, cancellationToken).ConfigureAwait(false);
        if (closeResult != WorkflowTaskCloseResolution.Closed)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.ConcurrencyConflict);
        }

        var successorTaskId = await _successorRepository.CreateAsync(
                preparation.Successor,
                scope,
                cancellationToken)
            .ConfigureAwait(false);

        var radicacionResult = await _radicacionRepository.UpdateIfRequiredAsync(
                topology,
                preparation.RadicacionTransition!,
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        var radicacionUpdated = radicacionResult == WorkflowRadicacionUpdateResolution.Updated;

        var auditLogId = await _auditRepository.CreateAsync(
                new TrustedWorkflowTerminationAudit(
                    command.WorkflowUserId,
                    command.TaskId,
                    locked.Task.StateId,
                    successorTaskId,
                    radicacionUpdated),
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        var result = new CompleteWorkflowTaskResult(
            command.TaskId,
            successorTaskId,
            radicacionUpdated,
            WorkflowTransitionConsistencyMode.AtomicRequired,
            auditLogId);

        await _idempotencyRepository.CompleteAsync(
                reservation,
                command.PayloadHash,
                locked.Task.StateId,
                result,
                scope,
                cancellationToken)
            .ConfigureAwait(false);

        return new CompleteWorkflowTaskServiceResult(CompleteWorkflowTaskServiceStatus.Completed, result, []);
    }

    private static bool HasValidServerBoundCommand(CompleteWorkflowTaskCommand command) =>
        command.TaskId > 0
        && command.WorkflowUserId > 0
        && command.TokenVersion > 0
        && command.HasExactlyOneSelection
        && command.IdempotencyKey.TaskId == command.TaskId
        && command.IdempotencyKey.WorkflowUserId == command.WorkflowUserId
        && command.IdempotencyKey.Operation == WorkflowTransitionOperation.Normal;

    private static CompleteWorkflowTaskServiceStatus? ToServiceStatus(WorkflowTerminationPreparationStatus status) =>
        status switch
        {
            WorkflowTerminationPreparationStatus.Ready => null,
            WorkflowTerminationPreparationStatus.AccessDenied => CompleteWorkflowTaskServiceStatus.AccessDenied,
            WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive => CompleteWorkflowTaskServiceStatus.TaskNotFoundOrInactive,
            WorkflowTerminationPreparationStatus.DeferredOperation => CompleteWorkflowTaskServiceStatus.DeferredOperation,
            WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable => CompleteWorkflowTaskServiceStatus.ManagedDestinationUnavailable,
            WorkflowTerminationPreparationStatus.PreparationUnavailable => CompleteWorkflowTaskServiceStatus.PreparationUnavailable,
            _ => CompleteWorkflowTaskServiceStatus.UnexpectedFailure
        };

    private static bool IsUsablePreparation(
        TrustedWorkflowTerminationPreparation preparation,
        CompleteWorkflowTaskCommand command) =>
        !string.IsNullOrWhiteSpace(preparation.WorkflowAlias)
        && preparation.ConnectorContext.TaskId == command.TaskId
        && preparation.ConnectorContext.UserId == command.WorkflowUserId
        && preparation.ConnectorContext.RouteId > 0
        && preparation.ConnectorContext.SourceActivityId > 0
        && preparation.Successor is not null
        && (!preparation.RequiresRadicacionUpdate || preparation.RadicacionTransition is not null)
        && (!command.HasManagedDestinationSelection
            || (preparation.IsManagedDestinationPreviewValid && preparation.ManagedConnectorId > 0));

    private static ResolvedTransitionConnector? ResolveSelectedConnector(
        CompleteWorkflowTaskCommand command,
        TrustedWorkflowTerminationPreparation preparation,
        IReadOnlyList<ResolvedTransitionConnector> connectors)
    {
        var connectorId = command.HasManualSelection
            ? command.ConnectorId!.Value
            : preparation.ManagedConnectorId;
        var matches = connectors.Where(connector => connector.Id == connectorId).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool MatchesTrustedSuccessorPlan(
        TrustedWorkflowTerminationPreparation preparation,
        ResolvedTransitionConnector connector) =>
        preparation.Successor is not null
        && preparation.Successor.RouteId == preparation.ConnectorContext.RouteId
        && (preparation.UsesVirtualDestinationPolicy
            || preparation.Successor.ActivityId == connector.DestinationActivityId);

    private static bool MatchesLockedTask(
        TransitionResolutionContext context,
        WorkflowLockedActiveTask task) =>
        task.TaskId == context.TaskId
        && task.WorkflowUserId == context.UserId
        && task.RouteId == context.RouteId
        && task.ActivityId == context.SourceActivityId
        && (!context.SourceFlowActivityId.HasValue || task.FlowActivityId == context.SourceFlowActivityId.Value)
        && (!context.WorkflowId.HasValue || task.FlowId == context.WorkflowId.Value);

    private sealed class WorkflowTerminationExecutionException : Exception
    {
        public WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus status)
        {
            Status = status;
        }

        public CompleteWorkflowTaskServiceStatus Status { get; }
    }
}
