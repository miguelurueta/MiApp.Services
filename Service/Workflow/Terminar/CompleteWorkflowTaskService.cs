using System.Diagnostics;
using MiApp.Services.Service.Workflow.Terminar.Errors;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowTerminationPreparationStatus
{
    Ready = 0,
    AccessDenied = 1,
    TaskNotFoundOrInactive = 2,
    DeferredOperation = 3,
    ManagedDestinationUnavailable = 4,
    PreparationUnavailable = 5,
    FinalActivityMissing = 6,
    FinalActivityAmbiguous = 7,
    PreviewTokenInvalid = 8,
    ResponseRequired = 9,
    ResponseIncomplete = 10,
    ResponseApprovalPending = 11,
    ConcurrencyConflict = 12, ConfigurationIncomplete = 13, ConnectorUnavailable = 14, UnexpectedFailure = 15, RuleValidationFailed = 16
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
    PreparationUnavailable = 13,
    EventConfigurationInvalid = 14,
    FinalActivityMissing = 15,
    FinalActivityAmbiguous = 16,
    PreviewTokenInvalid = 17,
    ResponseRequired = 18,
    ResponseIncomplete = 19,
    ResponseApprovalPending = 20,
    ConfigurationIncomplete = 21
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
    bool IsManagedDestinationPreviewValid,
    TrustedWorkflowSuccessorInstruction? Successor,
    TrustedRadicacionStateTransition? RadicacionTransition,
    IReadOnlySet<string> SatisfiedRequirements)
{
    public IReadOnlyList<ConnectorRuleViolation> RuleViolations { get; init; } = [];
    public WorkflowTerminationDiagnostic? Diagnostic { get; init; }
    public WorkflowTerminationPreparationKind Kind { get; init; } =
        WorkflowTerminationPreparationKind.ManualConnector;
    public ManagedDestinationSuccessorPlan? ManagedDestinationPlan { get; init; }
    public bool UsesVirtualDestinationPolicy { get; init; }
    public bool EmailNotificationEnabled { get; init; }
    public WorkflowTransitionOperation Operation { get; init; } = WorkflowTransitionOperation.Normal;
    public TrustedWorkflowStateInstruction? StateInstruction { get; init; } = Successor?.ToStateInstruction();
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
    public WorkflowTerminationDiagnostic? Diagnostic { get; init; }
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
    internal const string NotificationPendingCode = "EMAIL_NOTIFICATION_PENDING";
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
    private readonly IWorkflowEventCatalog _eventCatalog;
    private readonly IWorkflowBeforeTransitionPipeline _beforeTransitionPipeline;
    private readonly IWorkflowOutboxIntentFactory _outboxIntentFactory;
    private readonly IWorkflowOutboxRepository _outboxRepository;
    private readonly ILogger<CompleteWorkflowTaskService>? _logger;
    private readonly IWorkflowTaskNotificationDispatcher? _notificationDispatcher;
    private readonly ICurrentUserService? _currentUser;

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
        IWorkflowTerminationAuditRepository auditRepository,
        IWorkflowEventCatalog eventCatalog,
        IWorkflowBeforeTransitionPipeline beforeTransitionPipeline,
        IWorkflowOutboxIntentFactory outboxIntentFactory,
        IWorkflowOutboxRepository outboxRepository,
        ILogger<CompleteWorkflowTaskService>? logger = null,
        IWorkflowTaskNotificationDispatcher? notificationDispatcher = null,
        ICurrentUserService? currentUser = null)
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
        _eventCatalog = eventCatalog;
        _beforeTransitionPipeline = beforeTransitionPipeline;
        _outboxIntentFactory = outboxIntentFactory;
        _outboxRepository = outboxRepository;
        _logger = logger;
        _notificationDispatcher = notificationDispatcher;
        _currentUser = currentUser;
    }

    /// <summary>Normaliza la correlación y registra el diagnóstico seguro del resultado de terminación.</summary>
    /// <param name="command">Comando enlazado por el servidor con actor e intención.</param>
    /// <param name="cancellationToken">Cancelación del recorrido de terminación.</param>
    /// <returns>Resultado funcional confirmado, repetido o rechazado con causa técnica controlada.</returns>
    public async Task<CompleteWorkflowTaskServiceResult> CompleteAsync(
        CompleteWorkflowTaskCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        command = command with { RequestId = WorkflowTerminationErrorResponseFactory.NormalizeRequestId(command.RequestId) };
        var timer = Stopwatch.StartNew();
        var progress = new ExecutionProgress();
        using var scope = _logger?.BeginScope(new Dictionary<string, object?> { ["RequestId"] = command.RequestId });
        CompleteWorkflowTaskServiceResult result;
        try { result = await CompletarTerminacionWorkflowAsync(command, progress, cancellationToken).ConfigureAwait(false); }
        catch (OperationCanceledException exception)
        {
            var diagnostic = WorkflowTerminationDiagnostics.FromException(exception, progress.Operation);
            if (diagnostic.RollbackFailed || diagnostic.CleanupFailed)
                _logger?.LogWarning("Workflow cancellation secondary failure RequestId {RequestId} WorkflowUserId {WorkflowUserId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} RollbackFailed {RollbackFailed} CleanupFailed {CleanupFailed}",
                    command.RequestId, command.WorkflowUserId, "transaction", diagnostic.RollbackFailed ? "rollback" : "dispose-resources",
                    diagnostic.RollbackFailed ? "WORKFLOW_ROLLBACK_FAILED" : "WORKFLOW_RESOURCE_CLEANUP_FAILED", diagnostic.RollbackFailed, diagnostic.CleanupFailed);
            throw;
        }
        catch (Exception exception)
        {
            result = CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.UnexpectedFailure) with
            { Diagnostic = WorkflowTerminationDiagnostics.FromException(exception, progress.Operation) };
        }
        if (!result.IsSuccess)
        {
            var descriptor = WorkflowTerminationErrorCatalog.Get(result.Status);
            var metadata = result.Diagnostic is not null ? WorkflowTerminationDiagnostics.ToMetadata(result.Diagnostic)
                : new Dictionary<string, object?> { ["Stage"] = "validation", ["Operation"] = "validate-termination", ["TechnicalCode"] = descriptor.Code, ["TechnicalDetail"] = descriptor.Message };
            _logger?.Log(descriptor.HttpStatus >= 500 ? LogLevel.Error : LogLevel.Warning, "Workflow termination rejected RequestId {RequestId} WorkflowUserId {WorkflowUserId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} RollbackFailed {RollbackFailed}",
                command.RequestId, command.WorkflowUserId, metadata["Stage"], metadata["Operation"], metadata["TechnicalCode"], metadata["TechnicalDetail"],
                timer.Elapsed.TotalMilliseconds, descriptor.Code, descriptor.MetaStatus, result.Diagnostic?.RollbackFailed == true);
        }
        return result;
    }

    private sealed class ExecutionProgress
    {
        public WorkflowFailureOperation Operation { get; set; } = WorkflowFailureOperation.BindRequest;
    }

    /// <summary>Reconcilia replay, prepara y valida la transición y la ejecuta en la topología atómica antes de notificar.</summary>
    /// <param name="command">Intención autenticada con versión, selección y clave de idempotencia.</param>
    /// <param name="progress">Operación en curso que permite conservar diagnóstico si ocurre un fallo.</param>
    /// <param name="cancellationToken">Cancelación de preparación y confirmación.</param>
    /// <returns>Resultado confirmado/repetido o rechazo tipado sin ocultar causas disponibles.</returns>
    private async Task<CompleteWorkflowTaskServiceResult> CompletarTerminacionWorkflowAsync(
        CompleteWorkflowTaskCommand command, ExecutionProgress progress,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        if (!HasValidServerBoundCommand(command))
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.InvalidRequest);
        }

        // A committed result is authoritative even when the task has since
        // closed or a managed preview token has expired. The alias comes only
        // from the authenticated server context; no HTTP routing data is used.
        var workflowAlias = _currentUser?.GetClaimValue("defaulaliaswf")?.Trim();
        if (!string.IsNullOrWhiteSpace(workflowAlias))
        {
            progress.Operation = WorkflowFailureOperation.ReadIdempotency;
            var replay = await TryReplayCompletedAsync(command, workflowAlias, progress, cancellationToken)
                .ConfigureAwait(false);
            if (replay is not null)
            {
                return await ApplyNotificationAfterCommitAsync(
                        replay,
                        workflowAlias,
                        command,
                        emailNotificationEnabled: false,
                        CancellationToken.None)
                    .ConfigureAwait(false);
            }
        }

        progress.Operation = WorkflowFailureOperation.Prepare;
        var preparation = await _preparationResolver.ResolveAsync(command, cancellationToken)
            .ConfigureAwait(false);
        var preparationFailure = ToServiceStatus(preparation.Status);
        if (preparationFailure.HasValue)
        {
            if (preparationFailure.Value == CompleteWorkflowTaskServiceStatus.TaskNotFoundOrInactive
                && !string.IsNullOrWhiteSpace(preparation.WorkflowAlias))
            {
                var replay = await TryReplayCompletedAsync(
                        command,
                        preparation.WorkflowAlias,
                        progress,
                        cancellationToken)
                    .ConfigureAwait(false);
                if (replay is not null)
                {
                    return await ApplyNotificationAfterCommitAsync(
                            replay,
                            preparation.WorkflowAlias,
                            command,
                            emailNotificationEnabled: false,
                            CancellationToken.None)
                        .ConfigureAwait(false);
                }
            }

            _logger?.LogWarning(
                "Workflow termination preparation rejected. stage={Stage} requestId={RequestId} taskId={TaskId} workflowUserId={WorkflowUserId} errorCode={ErrorCode}",
                "ValidateFinal",
                command.RequestId,
                command.TaskId,
                command.WorkflowUserId,
                preparationFailure.Value);

            return CompleteWorkflowTaskServiceResult.Failure(preparationFailure.Value) with { RuleViolations = preparation.RuleViolations, Diagnostic = preparation.Diagnostic };
        }

        if (!IsUsablePreparation(preparation, command))
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.InvalidRequest);
        }

        var effectiveCommand = WithServerResolvedOperation(command, preparation.Operation);
        _logger?.LogInformation(
            "Workflow termination prepared. stage={Stage} requestId={RequestId} taskId={TaskId} workflowUserId={WorkflowUserId} operation={Operation}",
            "ValidateFinal",
            effectiveCommand.RequestId,
            effectiveCommand.TaskId,
            effectiveCommand.WorkflowUserId,
            preparation.Operation);

        ResolvedTransitionConnector? connector = null;
        if (preparation.Kind == WorkflowTerminationPreparationKind.ManualConnector)
        {
            progress.Operation = WorkflowFailureOperation.ReadConnectors;
            var connectors = await _connectorResolver.ResolveAsync(preparation.ConnectorContext, cancellationToken)
                .ConfigureAwait(false);
            connector = ResolveSelectedConnector(command, connectors);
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
        }

        progress.Operation = WorkflowFailureOperation.ResolveTopology;
        var topologyResult = await _topologyGate.ResolveAsync(
                new TrustedWorkflowTopologyRequest(
                    preparation.WorkflowAlias,
                    preparation.RadicacionAlias,
                    preparation.RequiresRadicacionUpdate)
                { RequiresManualRadicacionContext = preparation.RadicacionTransition?.ContextoInicialManual is not null },
                cancellationToken)
            .ConfigureAwait(false);
        if (!topologyResult.IsEligible || topologyResult.Topology is null)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.AtomicityUnavailable);
        }

        if (connector is not null)
        {
            progress.Operation = WorkflowFailureOperation.ResolveEvents;
            var beforeContext = CreateEventContext(effectiveCommand, preparation, connector, null, null);
            var beforePhase = preparation.Operation == WorkflowTransitionOperation.Final
                ? WorkflowEventPhase.BeforeFinalization
                : WorkflowEventPhase.BeforeTransition;
            var beforeEvents = await _eventCatalog
                .ResolveAsync(
                    beforeContext,
                    beforePhase,
                    WorkflowEventCapability.Validation,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!beforeEvents.CanExecute)
            {
                return CompleteWorkflowTaskServiceResult.RuleFailure(beforeEvents.Violations
                    .Select(ToConnectorViolation)
                    .ToArray());
            }

            var beforeResult = await _beforeTransitionPipeline
                .ValidateAsync(beforeContext, beforeEvents.Entries, cancellationToken)
                .ConfigureAwait(false);
            if (!beforeResult.Allowed)
            {
                return CompleteWorkflowTaskServiceResult.RuleFailure(beforeResult.Violations
                    .Select(ToConnectorViolation)
                    .ToArray());
            }
        }

        try
        {
            progress.Operation = WorkflowFailureOperation.Commit;
            var committed = await _unitOfWork.ExecuteAsync(
                    topologyResult.Topology,
                    (scope, transactionCancellationToken) => EjecutarTerminacionEnTransaccionAsync(
                        effectiveCommand,
                        preparation,
                        connector,
                        topologyResult.Topology,
                        scope,
                        transactionCancellationToken),
                    cancellationToken)
                .ConfigureAwait(false);
            return await ApplyNotificationAfterCommitAsync(
                    committed,
                    preparation.WorkflowAlias,
                    effectiveCommand,
                    connector is not null && preparation.EmailNotificationEnabled,
                    CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (WorkflowTerminationExecutionException exception)
        {
            return CompleteWorkflowTaskServiceResult.Failure(exception.Status) with { Diagnostic = exception.Data[WorkflowFailureEvidence.RollbackFailedKey] is true || exception.Data[WorkflowFailureEvidence.CleanupFailedKey] is true ? WorkflowTerminationDiagnostics.FromException(exception, progress.Operation) : null };
        }
        catch (WorkflowTransitionConcurrencyException exception)
        {
            return CompleteWorkflowTaskServiceResult.Failure(
                CompleteWorkflowTaskServiceStatus.ConcurrencyConflict) with { Diagnostic = WorkflowTerminationDiagnostics.FromException(exception, WorkflowFailureOperation.LockTask) };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (WorkflowTerminationPersistenceException exception)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.UnexpectedFailure) with
            { Diagnostic = WorkflowTerminationDiagnostics.FromException(exception, PersistenceOperation(exception.Stage)) };
        }
        catch (Exception exception)
        {
            return CompleteWorkflowTaskServiceResult.Failure(CompleteWorkflowTaskServiceStatus.UnexpectedFailure) with
            { Diagnostic = WorkflowTerminationDiagnostics.FromException(exception, progress.Operation) };
        }
    }

    private static WorkflowFailureOperation PersistenceOperation(string stage) => stage switch
    {
        "IdempotencyReserve" => WorkflowFailureOperation.ReserveIdempotency,
        "TaskLock" => WorkflowFailureOperation.LockTask,
        "TaskClose" => WorkflowFailureOperation.CloseSource,
        "SuccessorCreate" => WorkflowFailureOperation.CreateState,
        "RadicacionUpdate" => WorkflowFailureOperation.UpdateRadicacion,
        "AuditCreate" => WorkflowFailureOperation.WriteAudit,
        "IdempotencyComplete" => WorkflowFailureOperation.CompleteIdempotency,
        "OutboxResolve" => WorkflowFailureOperation.ResolveEvents,
        "OutboxPersist" => WorkflowFailureOperation.PersistOutbox,
        _ => WorkflowFailureOperation.Commit
    };

    private async Task<CompleteWorkflowTaskServiceResult> ApplyNotificationAfterCommitAsync(
        CompleteWorkflowTaskServiceResult committed,
        string workflowAlias,
        CompleteWorkflowTaskCommand command,
        bool emailNotificationEnabled,
        CancellationToken cancellationToken)
    {
        if (committed.Result is null)
        {
            return committed;
        }

        var isNewlyCommitted = committed.Status == CompleteWorkflowTaskServiceStatus.Completed
            && emailNotificationEnabled;
        var isPendingReplay = committed.Status == CompleteWorkflowTaskServiceStatus.Replayed
            && string.Equals(
                committed.Result.Notification.WarningCode,
                NotificationPendingCode,
                StringComparison.Ordinal);
        if (!isNewlyCommitted && !isPendingReplay)
            return committed;

        var createdStateId = committed.Result.CreatedStateId;
        if (_notificationDispatcher is null
            || command.CompanyId <= 0
            || createdStateId is not > 0)
        {
            var unavailable = new WorkflowTaskNotificationResult(
                WorkflowTaskNotificationStatus.Warning,
                "EMAIL_NOTIFICATION_NOT_CONFIGURED");
            LogNotificationOutcome(command, committed.Result, unavailable);
            return WithNotification(
                committed,
                unavailable, command);
        }

        try
        {
            var notification = await _notificationDispatcher.DispatchAsync(
                    new TrustedWorkflowTaskNotificationReference(
                        committed.Result.ClosedTaskId,
                        createdStateId.Value,
                        emailEnabled: true),
                    workflowAlias,
                    command.CompanyId,
                    cancellationToken)
                .ConfigureAwait(false);
            LogNotificationOutcome(command, committed.Result, notification);
            return WithNotification(committed, notification, command);
        }
        catch (Exception exception)
        {
            committed = committed with { Diagnostic = WorkflowTerminationDiagnostics.FromException(exception, WorkflowFailureOperation.RequestNotification) };
            var failure = new WorkflowTaskNotificationResult(
                WorkflowTaskNotificationStatus.Warning,
                "EMAIL_NOTIFICATION_ERROR");
            LogNotificationOutcome(command, committed.Result, failure);
            return WithNotification(
                committed,
                failure, command);
        }
    }

    private void LogNotificationOutcome(
        CompleteWorkflowTaskCommand command,
        CompleteWorkflowTaskResult result,
        WorkflowTaskNotificationResult notification)
    {
        var code = notification.WarningCode
            ?? (notification.Status == WorkflowTaskNotificationStatus.Accepted
                ? "EMAIL_ACCEPTED"
                : "EMAIL_NOT_REQUESTED");
        code = code is "EMAIL_ACCEPTED" or "EMAIL_NOT_REQUESTED" or "EMAIL_NOTIFICATION_ERROR"
            or "EMAIL_NOTIFICATION_CONTEXT_UNAVAILABLE" or "EMAIL_NOTIFICATION_NO_RECIPIENT" or "EMAIL_NOTIFICATION_NOT_CONFIGURED"
            or "EMAIL_PARTIAL_SUCCESS" or "EMAIL_DISPATCH_PERSISTED_WARNING" or "EMAIL_DISPATCH_REJECTED"
            ? code : "EMAIL_NOTIFICATION_WARNING";
        if (notification.Status == WorkflowTaskNotificationStatus.Accepted)
        {
            _logger?.LogInformation(
                "Workflow task notification accepted. requestId={RequestId} taskId={TaskId} createdStateId={CreatedStateId} messageId={MessageId} code={Code}",
                command.RequestId,
                result.ClosedTaskId,
                result.CreatedStateId,
                notification.MessageId,
                code);
            return;
        }

        _logger?.LogWarning(
            "Workflow task notification warning. requestId={RequestId} taskId={TaskId} createdStateId={CreatedStateId} messageId={MessageId} code={Code}",
            command.RequestId,
            result.ClosedTaskId,
            result.CreatedStateId,
            notification.MessageId,
            code);
    }

    private CompleteWorkflowTaskServiceResult WithNotification(
        CompleteWorkflowTaskServiceResult committed,
        WorkflowTaskNotificationResult notification, CompleteWorkflowTaskCommand command)
    {
        if (notification.Status == WorkflowTaskNotificationStatus.Warning)
        {
            committed = committed with { Diagnostic = committed.Diagnostic ?? new(WorkflowFailureOperation.RequestNotification,
                notification.WarningCode switch
                {
                    "EMAIL_NOTIFICATION_CONTEXT_UNAVAILABLE" => WorkflowFailureCause.NotificationContextUnavailable,
                    "EMAIL_NOTIFICATION_NO_RECIPIENT" => WorkflowFailureCause.NotificationNoRecipient,
                    "EMAIL_NOTIFICATION_NOT_CONFIGURED" => WorkflowFailureCause.NotificationNotConfigured,
                    "EMAIL_PARTIAL_SUCCESS" => WorkflowFailureCause.NotificationPartialSuccess,
                    "EMAIL_DISPATCH_PERSISTED_WARNING" => WorkflowFailureCause.NotificationPersistedWarning,
                    "EMAIL_DISPATCH_REJECTED" => WorkflowFailureCause.NotificationDispatchRejected,
                    _ => WorkflowFailureCause.Unknown
                }) };
            var metadata = WorkflowTerminationDiagnostics.ToMetadata(committed.Diagnostic);
            _logger?.LogWarning("Workflow notification diagnostic RequestId {RequestId} WorkflowUserId {WorkflowUserId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail}",
                command.RequestId, command.WorkflowUserId, metadata["Stage"], metadata["Operation"], metadata["TechnicalCode"], metadata["TechnicalDetail"]);
        }
        return committed with
        {
            Result = committed.Result! with { Notification = notification }
        };
    }

    /// <summary>Revalida el plan autorizado bajo bloqueo y coordina cierre, sucesor, DA, auditoría e intención.</summary>
    /// <param name="command">Intención autenticada con versión y clave de idempotencia.</param>
    /// <param name="preparation">Plan backend que distingue actividad efectiva y destino virtual.</param>
    /// <param name="connector">Conector canónico reconsultado; nulo para destino gestionado.</param>
    /// <param name="topology">Esquemas y capacidades transaccionales autorizados.</param>
    /// <param name="scope">Conexión y transacción compartidas del motor.</param>
    /// <param name="cancellationToken">Cancelación de reservas y escrituras.</param>
    /// <returns>Resultado canónico preparado para commit o excepción que provoca rollback.</returns>
    private async Task<CompleteWorkflowTaskServiceResult> EjecutarTerminacionEnTransaccionAsync(
        CompleteWorkflowTaskCommand command,
        TrustedWorkflowTerminationPreparation preparation,
        ResolvedTransitionConnector? connector,
        WorkflowAtomicTopology topology,
        WorkflowTransitionScope scope,
        CancellationToken cancellationToken)
    {
        var persistenceStage = "IdempotencyReserve";
        try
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

        persistenceStage = "TaskLock";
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

        var lockedEffectiveWorkflowUserId = ResolveEffectiveWorkflowUserId(locked.Task);
        if (lockedEffectiveWorkflowUserId is null
            || lockedEffectiveWorkflowUserId.Value != command.WorkflowUserId)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.AccessDenied);
        }

        if (!MatchesLockedTask(preparation.ConnectorContext, locked.Task)
            || locked.Task.RouteId != preparation.StateInstruction!.RouteId
            || (connector is not null
                && !MatchesTrustedSuccessorPlan(preparation, connector)))
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.ConcurrencyConflict);
        }

        persistenceStage = "TaskClose";
        var closeResult = await _taskRepository.CloseAsync(locked, scope, cancellationToken).ConfigureAwait(false);
        if (closeResult != WorkflowTaskCloseResolution.Closed)
        {
            throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.ConcurrencyConflict);
        }

        persistenceStage = "SuccessorCreate";
        var createdStateId = preparation.Operation == WorkflowTransitionOperation.Final
            ? await _successorRepository.CreateStateAsync(
                    command.TaskId,
                    preparation.StateInstruction,
                    scope,
                    cancellationToken)
                .ConfigureAwait(false)
            : await _successorRepository.CreateAsync(
                    command.TaskId,
                    preparation.Successor!,
                    scope,
                    cancellationToken)
                .ConfigureAwait(false);

        persistenceStage = "RadicacionUpdate";
        var radicacionResult = await _radicacionRepository.UpdateIfRequiredAsync(
                topology,
                preparation.RadicacionTransition!,
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        var radicacionUpdated = radicacionResult == WorkflowRadicacionUpdateResolution.Updated;

        persistenceStage = "AuditCreate";
        var auditLogId = await _auditRepository.CreateAsync(
                new TrustedWorkflowTerminationAudit(
                    command.WorkflowUserId,
                    command.TaskId,
                    locked.Task.StateId,
                    preparation.Operation == WorkflowTransitionOperation.Normal ? createdStateId : null,
                    radicacionUpdated,
                    createdStateId,
                    preparation.Operation)
                {
                    Source = preparation.Kind == WorkflowTerminationPreparationKind.ManagedDestination
                        ? WorkflowTerminationSource.ManagedDestination
                        : WorkflowTerminationSource.ManualConnector,
                    ConnectorId = preparation.Kind == WorkflowTerminationPreparationKind.ManualConnector
                        ? command.ConnectorId
                        : null
                },
                scope,
                cancellationToken)
            .ConfigureAwait(false);
        var result = preparation.Operation == WorkflowTransitionOperation.Final
            ? CompleteWorkflowTaskResult.Final(
                command.TaskId,
                createdStateId,
                radicacionUpdated,
                WorkflowTransitionConsistencyMode.AtomicRequired,
                auditLogId)
            : new CompleteWorkflowTaskResult(
                command.TaskId,
                createdStateId,
                radicacionUpdated,
                WorkflowTransitionConsistencyMode.AtomicRequired,
                auditLogId);
        if (preparation.EmailNotificationEnabled)
        {
            result = result with
            {
                Notification = new WorkflowTaskNotificationResult(
                    WorkflowTaskNotificationStatus.Warning,
                    NotificationPendingCode)
            };
        }

        if (connector is not null)
        {
            persistenceStage = "OutboxResolve";
            var afterContext = CreateEventContext(command, preparation, connector, createdStateId, auditLogId);
            var afterPhase = preparation.Operation == WorkflowTransitionOperation.Final
                ? WorkflowEventPhase.AfterFinalization
                : WorkflowEventPhase.AfterTransition;
            var afterEvents = await _eventCatalog
                .ResolveAsync(
                    afterContext,
                    afterPhase,
                    WorkflowEventCapability.Integration,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!afterEvents.CanExecute)
            {
                throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.EventConfigurationInvalid);
            }

            var compensableEvents = await _eventCatalog
                .ResolveAsync(
                    afterContext,
                    WorkflowEventPhase.CompensableIntegration,
                    WorkflowEventCapability.Compensation,
                    cancellationToken)
                .ConfigureAwait(false);
            if (!compensableEvents.CanExecute)
            {
                throw new WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus.EventConfigurationInvalid);
            }

            var posteriorEvents = afterEvents.Entries.Concat(compensableEvents.Entries).ToArray();
            var intents = _outboxIntentFactory.CreatePosteriorIntents(
                afterContext,
                posteriorEvents,
                DateTimeOffset.UtcNow);
            persistenceStage = "OutboxPersist";
            await _outboxRepository.PersistAsync(intents, scope, cancellationToken).ConfigureAwait(false);
            _logger?.LogInformation(
                "Workflow outbox intents persisted. stage={Stage} requestId={RequestId} taskId={TaskId} successorTaskId={SuccessorTaskId} connectorId={ConnectorId} intents={Intents}",
                "OutboxPersist",
                afterContext.RequestId,
                afterContext.TaskId,
                afterContext.SuccessorTaskId,
                afterContext.ConnectorId,
                intents.Count);
        }

        persistenceStage = "IdempotencyComplete";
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
        catch (WorkflowTerminationExecutionException)
        {
            throw;
        }
        catch (WorkflowTransitionConcurrencyException)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            throw new WorkflowTerminationPersistenceException(persistenceStage, exception);
        }
    }

    private async Task<CompleteWorkflowTaskServiceResult?> TryReplayCompletedAsync(
        CompleteWorkflowTaskCommand command,
        string workflowAlias,
        ExecutionProgress progress,
        CancellationToken cancellationToken)
    {
        progress.Operation = WorkflowFailureOperation.ResolveTopology;
        var topologyResult = await _topologyGate.ResolveAsync(
                new TrustedWorkflowTopologyRequest(workflowAlias, null, false),
                cancellationToken)
            .ConfigureAwait(false);
        if (!topologyResult.IsEligible || topologyResult.Topology is null)
        {
            return null;
        }

        progress.Operation = WorkflowFailureOperation.ReadIdempotency;
        return await _unitOfWork.ExecuteAsync<CompleteWorkflowTaskServiceResult?>(
                topologyResult.Topology,
                async (scope, transactionCancellationToken) =>
                {
                    foreach (var operation in new[]
                             {
                                 WorkflowTransitionOperation.Normal,
                                 WorkflowTransitionOperation.Final
                             })
                    {
                        var replayKey = new WorkflowIdempotencyKey(
                            command.TaskId,
                            command.WorkflowUserId,
                            operation,
                            command.IdempotencyKey.ClientRequestId);
                        var replay = await _idempotencyRepository.ReplayAsync(
                                replayKey,
                                command.PayloadHash,
                                scope,
                                transactionCancellationToken)
                            .ConfigureAwait(false);

                        if (replay.Resolution == WorkflowIdempotencyResolution.Conflict
                            || (replay.Resolution == WorkflowIdempotencyResolution.Proceed
                                && replay.RecordId.HasValue))
                        {
                            return CompleteWorkflowTaskServiceResult.Failure(
                                CompleteWorkflowTaskServiceStatus.IdempotencyConflict);
                        }

                        if (replay.Resolution == WorkflowIdempotencyResolution.Replay)
                        {
                            return new CompleteWorkflowTaskServiceResult(
                                CompleteWorkflowTaskServiceStatus.Replayed,
                                replay.CanonicalResult,
                                []);
                        }
                    }

                    return null;
                },
                cancellationToken)
            .ConfigureAwait(false);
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
            WorkflowTerminationPreparationStatus.RuleValidationFailed => CompleteWorkflowTaskServiceStatus.RuleValidationFailed,
            WorkflowTerminationPreparationStatus.ConcurrencyConflict => CompleteWorkflowTaskServiceStatus.ConcurrencyConflict,
            WorkflowTerminationPreparationStatus.ConfigurationIncomplete => CompleteWorkflowTaskServiceStatus.ConfigurationIncomplete,
            WorkflowTerminationPreparationStatus.ConnectorUnavailable => CompleteWorkflowTaskServiceStatus.ConnectorUnavailable,
            WorkflowTerminationPreparationStatus.UnexpectedFailure => CompleteWorkflowTaskServiceStatus.UnexpectedFailure,
            WorkflowTerminationPreparationStatus.AccessDenied => CompleteWorkflowTaskServiceStatus.AccessDenied,
            WorkflowTerminationPreparationStatus.TaskNotFoundOrInactive => CompleteWorkflowTaskServiceStatus.TaskNotFoundOrInactive,
            WorkflowTerminationPreparationStatus.DeferredOperation => CompleteWorkflowTaskServiceStatus.DeferredOperation,
            WorkflowTerminationPreparationStatus.ManagedDestinationUnavailable => CompleteWorkflowTaskServiceStatus.ManagedDestinationUnavailable,
            WorkflowTerminationPreparationStatus.PreparationUnavailable => CompleteWorkflowTaskServiceStatus.PreparationUnavailable,
            WorkflowTerminationPreparationStatus.FinalActivityMissing => CompleteWorkflowTaskServiceStatus.FinalActivityMissing,
            WorkflowTerminationPreparationStatus.FinalActivityAmbiguous => CompleteWorkflowTaskServiceStatus.FinalActivityAmbiguous,
            WorkflowTerminationPreparationStatus.PreviewTokenInvalid => CompleteWorkflowTaskServiceStatus.PreviewTokenInvalid,
            WorkflowTerminationPreparationStatus.ResponseRequired => CompleteWorkflowTaskServiceStatus.ResponseRequired,
            WorkflowTerminationPreparationStatus.ResponseIncomplete => CompleteWorkflowTaskServiceStatus.ResponseIncomplete,
            WorkflowTerminationPreparationStatus.ResponseApprovalPending => CompleteWorkflowTaskServiceStatus.ResponseApprovalPending,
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
        && preparation.StateInstruction is not null
        && (preparation.Operation == WorkflowTransitionOperation.Final
            ? preparation.Successor is null
                && preparation.StateInstruction.Operation == WorkflowTransitionOperation.Final
            : preparation.Successor is not null)
        && (!preparation.RequiresRadicacionUpdate || preparation.RadicacionTransition is not null)
        && (preparation.Kind switch
        {
            WorkflowTerminationPreparationKind.ManualConnector =>
                command.HasManualSelection
                && command.ConnectorId is > 0
                && preparation.ManagedDestinationPlan is null,
            WorkflowTerminationPreparationKind.ManagedDestination =>
                command.HasManagedDestinationSelection
                && preparation.IsManagedDestinationPreviewValid
                && preparation.ManagedDestinationPlan is not null
                && preparation.Successor is not null
                && MatchesManagedDestinationPlan(preparation),
            _ => false
        });

    private static bool MatchesManagedDestinationPlan(
        TrustedWorkflowTerminationPreparation preparation)
    {
        var plan = preparation.ManagedDestinationPlan!;
        var successor = preparation.Successor!;
        return plan.RouteId == successor.RouteId
            && plan.ActivityId == successor.ActivityId
            && plan.WorkflowUserId == successor.WorkflowUserId
            && plan.WorkflowGroupId > 0
            && successor.WorkflowGroupId is null
            && successor.HasExactlyOneDestination;
    }

    private static ResolvedTransitionConnector? ResolveSelectedConnector(
        CompleteWorkflowTaskCommand command,
        IReadOnlyList<ResolvedTransitionConnector> connectors)
    {
        var connectorId = command.ConnectorId!.Value;
        var matches = connectors.Where(connector => connector.Id == connectorId).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private static bool MatchesTrustedSuccessorPlan(
        TrustedWorkflowTerminationPreparation preparation,
        ResolvedTransitionConnector connector) =>
        preparation.StateInstruction is not null
        && preparation.StateInstruction.RouteId == preparation.ConnectorContext.RouteId
        && (preparation.UsesVirtualDestinationPolicy
            || preparation.StateInstruction.ActivityId == connector.DestinationActivityId);

    private static bool MatchesLockedTask(
        TransitionResolutionContext context,
        WorkflowLockedActiveTask task)
    {
        var effectiveWorkflowUserId = ResolveEffectiveWorkflowUserId(task);
        return effectiveWorkflowUserId is not null
            && task.TaskId == context.TaskId
            && effectiveWorkflowUserId.Value == context.UserId
            && task.RouteId == context.RouteId
            && task.ActivityId == context.SourceActivityId
            && (!context.SourceFlowActivityId.HasValue || task.FlowActivityId == context.SourceFlowActivityId.Value)
            && (!context.WorkflowId.HasValue || task.FlowId == context.WorkflowId.Value);
    }

    private static int? ResolveEffectiveWorkflowUserId(WorkflowLockedActiveTask task)
    {
        if (task.FlowId > 0 && task.FlowWorkflowUserId > 0)
        {
            if (task.WorkflowUserId > 0 && task.WorkflowUserId != task.FlowWorkflowUserId)
            {
                return null;
            }

            return task.FlowWorkflowUserId;
        }

        return task.WorkflowUserId > 0 ? task.WorkflowUserId : null;
    }

    private static WorkflowEventContext CreateEventContext(
        CompleteWorkflowTaskCommand command,
        TrustedWorkflowTerminationPreparation preparation,
        ResolvedTransitionConnector connector,
        long? createdStateId,
        long? auditLogId) =>
        new(
            auditLogId ?? command.TaskId,
            command.TaskId,
            preparation.Operation == WorkflowTransitionOperation.Normal ? createdStateId : null,
            connector.Id,
            command.WorkflowUserId,
            preparation.WorkflowAlias,
            preparation.RadicacionAlias,
            command.IdempotencyKey,
            command.RequestId,
            1)
        {
            CreatedStateId = createdStateId
        };

    private static CompleteWorkflowTaskCommand WithServerResolvedOperation(
        CompleteWorkflowTaskCommand command,
        WorkflowTransitionOperation operation) =>
        command with
        {
            IdempotencyKey = new WorkflowIdempotencyKey(
                command.TaskId,
                command.WorkflowUserId,
                operation,
                command.IdempotencyKey.ClientRequestId)
        };

    private static ConnectorRuleViolation ToConnectorViolation(WorkflowEventViolation violation) =>
        new(
            violation.Code,
            violation.UserMessage,
            violation.Rule ?? "workflow-event",
            "Error",
            violation.Metadata);

    private sealed class WorkflowTerminationExecutionException : Exception
    {
        public WorkflowTerminationExecutionException(CompleteWorkflowTaskServiceStatus status)
        {
            Status = status;
        }

        public CompleteWorkflowTaskServiceStatus Status { get; }
    }

    private sealed class WorkflowTerminationPersistenceException(
        string stage,
        Exception innerException)
        : InvalidOperationException("Workflow termination persistence failed.", innerException)
    {
        public string Stage { get; } = stage;
    }
}
