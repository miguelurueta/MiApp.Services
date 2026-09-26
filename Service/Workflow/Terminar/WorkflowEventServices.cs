using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowEventCatalogResolutionStatus
{
    Valid = 1,
    NotApproved = 2,
    ConfigurationInvalid = 3
}

public sealed record WorkflowEventCatalogResolution(
    WorkflowEventCatalogResolutionStatus Status,
    IReadOnlyList<WorkflowEventCatalogEntry> Entries,
    IReadOnlyList<WorkflowEventViolation> Violations)
{
    public bool CanExecute => Status == WorkflowEventCatalogResolutionStatus.Valid;

    public static WorkflowEventCatalogResolution Success(IReadOnlyList<WorkflowEventCatalogEntry> entries) =>
        new(WorkflowEventCatalogResolutionStatus.Valid, entries, []);

    public static WorkflowEventCatalogResolution Failure(
        WorkflowEventCatalogResolutionStatus status,
        params WorkflowEventViolation[] violations) =>
        new(status, [], violations);
}

public interface IWorkflowEventCatalog
{
    Task<WorkflowEventCatalogResolution> ResolveAsync(
        WorkflowEventContext context,
        WorkflowEventPhase phase,
        WorkflowEventCapability requiredCapability,
        CancellationToken cancellationToken);
}

public interface IBeforeTransitionHandler
{
    string HandlerKey { get; }

    Task<BeforeTransitionResult> ValidateAsync(
        WorkflowEventContext context,
        CancellationToken cancellationToken);
}

public interface IAfterTransitionHandler
{
    string HandlerKey { get; }

    Task<WorkflowEventDispatchResult> ExecuteAsync(
        WorkflowOutboxMessage message,
        CancellationToken cancellationToken);
}

public interface ICompensableIntegrationHandler
{
    string HandlerKey { get; }

    Task<WorkflowEventDispatchResult> ExecuteAsync(
        WorkflowOutboxMessage message,
        CancellationToken cancellationToken);
}

public interface IWorkflowEventHandlerRegistry
{
    IBeforeTransitionHandler? ResolveBefore(string handlerKey);
    IAfterTransitionHandler? ResolveAfter(string handlerKey);
    ICompensableIntegrationHandler? ResolveCompensable(string handlerKey);
}

public interface IWorkflowBeforeTransitionPipeline
{
    Task<BeforeTransitionResult> ValidateAsync(
        WorkflowEventContext context,
        IReadOnlyList<WorkflowEventCatalogEntry> entries,
        CancellationToken cancellationToken);
}

public interface IWorkflowOutboxIntentFactory
{
    IReadOnlyList<WorkflowOutboxIntent> CreatePosteriorIntents(
        WorkflowEventContext context,
        IReadOnlyList<WorkflowEventCatalogEntry> entries,
        DateTimeOffset occurredAtUtc);
}

public interface IWorkflowOutboxDispatcher
{
    Task<WorkflowEventDispatchResult?> DispatchNextAsync(
        string leaseOwner,
        CancellationToken cancellationToken);
}

public sealed class WorkflowEventCatalog : IWorkflowEventCatalog
{
    private readonly IWorkflowEventCatalogRepository _repository;
    private readonly ILogger<WorkflowEventCatalog>? _logger;

    public WorkflowEventCatalog(
        IWorkflowEventCatalogRepository repository,
        ILogger<WorkflowEventCatalog>? logger = null)
    {
        _repository = repository;
        _logger = logger;
    }

    public async Task<WorkflowEventCatalogResolution> ResolveAsync(
        WorkflowEventContext context,
        WorkflowEventPhase phase,
        WorkflowEventCapability requiredCapability,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        if (phase is WorkflowEventPhase.BeforeFinalization or WorkflowEventPhase.AfterFinalization)
        {
            return Invalid("WORKFLOW_EVENT_CONFIGURATION_INVALID", "Los eventos de finalización no están habilitados.");
        }

        var entries = await _repository
            .GetConfiguredEventsAsync(context, phase, cancellationToken)
            .ConfigureAwait(false);
        if (entries.Count == 0)
        {
            _logger?.LogInformation(
                "Workflow event catalog resolved no entries. stage={Stage} requestId={RequestId} taskId={TaskId} phase={Phase} capability={Capability}",
                "BeforeValidate",
                context.RequestId,
                context.TaskId,
                phase,
                requiredCapability);
            return WorkflowEventCatalogResolution.Success([]);
        }

        var approved = new List<WorkflowEventCatalogEntry>(entries.Count);
        foreach (var entry in entries)
        {
            if (entry.Phase != phase)
            {
                return Invalid("WORKFLOW_EVENT_CONFIGURATION_INVALID", "La fase configurada del evento no coincide.");
            }

            if (entry.ApprovalState != WorkflowEventApprovalState.Approved || !entry.FeatureFlagEnabled)
            {
                return WorkflowEventCatalogResolution.Failure(
                    WorkflowEventCatalogResolutionStatus.NotApproved,
                    new WorkflowEventViolation(
                        "WORKFLOW_EVENT_NOT_APPROVED",
                        "El evento de workflow no está aprobado o no está habilitado."));
            }

            if (entry.IsPlugin)
            {
                return Invalid("WORKFLOW_EVENT_CONFIGURATION_INVALID", "Los plugins excepcionales no están habilitados para esta transición.");
            }

            if (!entry.Capabilities.Contains(requiredCapability))
            {
                return Invalid("WORKFLOW_EVENT_CONFIGURATION_INVALID", "La capacidad configurada no corresponde a la fase del evento.");
            }

            approved.Add(entry);
        }

        _logger?.LogInformation(
            "Workflow event catalog resolved entries. stage={Stage} requestId={RequestId} taskId={TaskId} phase={Phase} capability={Capability} entries={Entries}",
            phase == WorkflowEventPhase.BeforeTransition ? "BeforeValidate" : "OutboxPersist",
            context.RequestId,
            context.TaskId,
            phase,
            requiredCapability,
            approved.Count);
        return WorkflowEventCatalogResolution.Success(approved);

        static WorkflowEventCatalogResolution Invalid(string code, string userMessage) =>
            WorkflowEventCatalogResolution.Failure(
                WorkflowEventCatalogResolutionStatus.ConfigurationInvalid,
                new WorkflowEventViolation(code, userMessage));
    }
}

public sealed class WorkflowEventHandlerRegistry : IWorkflowEventHandlerRegistry
{
    private readonly IReadOnlyDictionary<string, IBeforeTransitionHandler> _beforeHandlers;
    private readonly IReadOnlyDictionary<string, IAfterTransitionHandler> _afterHandlers;
    private readonly IReadOnlyDictionary<string, ICompensableIntegrationHandler> _compensableHandlers;

    public WorkflowEventHandlerRegistry(
        IEnumerable<IBeforeTransitionHandler> beforeHandlers,
        IEnumerable<IAfterTransitionHandler> afterHandlers,
        IEnumerable<ICompensableIntegrationHandler> compensableHandlers)
    {
        _beforeHandlers = beforeHandlers.ToDictionary(static handler => handler.HandlerKey, StringComparer.OrdinalIgnoreCase);
        _afterHandlers = afterHandlers.ToDictionary(static handler => handler.HandlerKey, StringComparer.OrdinalIgnoreCase);
        _compensableHandlers = compensableHandlers.ToDictionary(static handler => handler.HandlerKey, StringComparer.OrdinalIgnoreCase);
    }

    public IBeforeTransitionHandler? ResolveBefore(string handlerKey) =>
        _beforeHandlers.GetValueOrDefault(handlerKey);

    public IAfterTransitionHandler? ResolveAfter(string handlerKey) =>
        _afterHandlers.GetValueOrDefault(handlerKey);

    public ICompensableIntegrationHandler? ResolveCompensable(string handlerKey) =>
        _compensableHandlers.GetValueOrDefault(handlerKey);
}

public sealed class WorkflowBeforeTransitionPipeline : IWorkflowBeforeTransitionPipeline
{
    private readonly IWorkflowEventHandlerRegistry _registry;
    private readonly ILogger<WorkflowBeforeTransitionPipeline>? _logger;

    public WorkflowBeforeTransitionPipeline(
        IWorkflowEventHandlerRegistry registry,
        ILogger<WorkflowBeforeTransitionPipeline>? logger = null)
    {
        _registry = registry;
        _logger = logger;
    }

    public async Task<BeforeTransitionResult> ValidateAsync(
        WorkflowEventContext context,
        IReadOnlyList<WorkflowEventCatalogEntry> entries,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entries);

        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var handler = _registry.ResolveBefore(entry.HandlerKey);
            if (handler is null)
            {
                _logger?.LogWarning(
                    "Workflow before event handler missing. stage={Stage} requestId={RequestId} taskId={TaskId} eventName={EventName} version={Version} errorCode={ErrorCode}",
                    "BeforeValidate",
                    context.RequestId,
                    context.TaskId,
                    entry.EventName,
                    entry.Version,
                    "WORKFLOW_EVENT_CONFIGURATION_INVALID");
                return BeforeTransitionResult.Veto(new WorkflowEventViolation(
                    "WORKFLOW_EVENT_CONFIGURATION_INVALID",
                    "El handler previo configurado no existe o no está registrado."));
            }

            var result = await handler.ValidateAsync(context, cancellationToken).ConfigureAwait(false);
            if (!result.Allowed)
            {
                _logger?.LogInformation(
                    "Workflow before event vetoed transition. stage={Stage} requestId={RequestId} taskId={TaskId} eventName={EventName} version={Version} errorCode={ErrorCode}",
                    "BeforeValidate",
                    context.RequestId,
                    context.TaskId,
                    entry.EventName,
                    entry.Version,
                    result.Violations.FirstOrDefault()?.Code ?? "WORKFLOW_BEFORE_EVENT_VETOED");
                return result;
            }
        }

        _logger?.LogInformation(
            "Workflow before event pipeline allowed transition. stage={Stage} requestId={RequestId} taskId={TaskId} entries={Entries}",
            "BeforeValidate",
            context.RequestId,
            context.TaskId,
            entries.Count);
        return BeforeTransitionResult.Allow();
    }
}

public sealed class WorkflowOutboxIntentFactory : IWorkflowOutboxIntentFactory
{
    public IReadOnlyList<WorkflowOutboxIntent> CreatePosteriorIntents(
        WorkflowEventContext context,
        IReadOnlyList<WorkflowEventCatalogEntry> entries,
        DateTimeOffset occurredAtUtc)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(entries);

        return entries
            .Where(static entry => entry.Phase is WorkflowEventPhase.AfterTransition or WorkflowEventPhase.CompensableIntegration)
            .Select(entry => new WorkflowOutboxIntent(
                Guid.NewGuid(),
                entry.EventName,
                entry.Version,
                entry.Phase,
                context,
                entry.HandlerKey,
                CreateMinimalPayload(context, entry),
                $"{entry.EventName}:{entry.Version}:{context.TransitionId}:{context.IdempotencyKey.ClientRequestId}",
                context.RequestId,
                occurredAtUtc))
            .ToArray();
    }

    private static string CreateMinimalPayload(WorkflowEventContext context, WorkflowEventCatalogEntry entry) =>
        string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $$"""
            {"eventName":"{{entry.EventName}}","version":{{entry.Version}},"phase":"{{entry.Phase}}","transitionId":{{context.TransitionId}},"taskId":{{context.TaskId}},"successorTaskId":{{NullableLong(context.SuccessorTaskId)}},"connectorId":{{NullableLong(context.ConnectorId)}},"workflowUserId":{{context.WorkflowUserId}},"requestId":"{{context.RequestId}}","contractVersion":{{context.ContractVersion}}}
            """);

    private static string NullableLong(long? value) =>
        value.HasValue ? value.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "null";
}

public sealed class WorkflowOutboxDispatcher : IWorkflowOutboxDispatcher
{
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromSeconds(30);
    private readonly IWorkflowOutboxRepository _repository;
    private readonly IWorkflowEventHandlerRegistry _registry;
    private readonly ILogger<WorkflowOutboxDispatcher>? _logger;

    public WorkflowOutboxDispatcher(
        IWorkflowOutboxRepository repository,
        IWorkflowEventHandlerRegistry registry,
        ILogger<WorkflowOutboxDispatcher>? logger = null)
    {
        _repository = repository;
        _registry = registry;
        _logger = logger;
    }

    public async Task<WorkflowEventDispatchResult?> DispatchNextAsync(
        string leaseOwner,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(leaseOwner);
        cancellationToken.ThrowIfCancellationRequested();

        var claim = await _repository
            .ClaimNextAsync(leaseOwner, LeaseDuration, cancellationToken)
            .ConfigureAwait(false);
        if (claim is null)
        {
            _logger?.LogInformation(
                "Workflow outbox claim found no work. stage={Stage} leaseOwner={LeaseOwner}",
                "OutboxClaim",
                leaseOwner);
            return null;
        }

        _logger?.LogInformation(
            "Workflow outbox message claimed. stage={Stage} outboxId={OutboxId} eventName={EventName} version={Version} correlationId={CorrelationId}",
            "OutboxClaim",
            claim.Message.OutboxId,
            claim.Message.EventName,
            claim.Message.Version,
            claim.Message.CorrelationId);
        var result = await ExecuteAsync(claim.Message, cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            await _repository.MarkSucceededAsync(claim, result, cancellationToken).ConfigureAwait(false);
            _logger?.LogInformation(
                "Workflow outbox message dispatched. stage={Stage} outboxId={OutboxId} eventName={EventName} version={Version} correlationId={CorrelationId}",
                "Dispatch",
                claim.Message.OutboxId,
                claim.Message.EventName,
                claim.Message.Version,
                claim.Message.CorrelationId);
        }
        else if (result.Retryable)
        {
            await _repository
                .MarkRetryAsync(claim, result, DateTimeOffset.UtcNow.AddMinutes(5), cancellationToken)
                .ConfigureAwait(false);
            _logger?.LogWarning(
                "Workflow outbox message scheduled for retry. stage={Stage} outboxId={OutboxId} eventName={EventName} version={Version} correlationId={CorrelationId} errorCode={ErrorCode}",
                "Retry",
                claim.Message.OutboxId,
                claim.Message.EventName,
                claim.Message.Version,
                claim.Message.CorrelationId,
                result.Code);
        }
        else
        {
            await _repository.MarkDeadLetterAsync(claim, result, cancellationToken).ConfigureAwait(false);
            _logger?.LogWarning(
                "Workflow outbox message dead-lettered. stage={Stage} outboxId={OutboxId} eventName={EventName} version={Version} correlationId={CorrelationId} errorCode={ErrorCode}",
                "DeadLetter",
                claim.Message.OutboxId,
                claim.Message.EventName,
                claim.Message.Version,
                claim.Message.CorrelationId,
                result.Code);
        }

        return result;
    }

    private async Task<WorkflowEventDispatchResult> ExecuteAsync(
        WorkflowOutboxMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            return message.Phase switch
            {
                WorkflowEventPhase.AfterTransition => await ExecuteAfterAsync(message, cancellationToken).ConfigureAwait(false),
                WorkflowEventPhase.CompensableIntegration => await ExecuteCompensableAsync(message, cancellationToken).ConfigureAwait(false),
                _ => WorkflowEventDispatchResult.DeadLetter(
                    "WORKFLOW_EVENT_CONFIGURATION_INVALID",
                    "La fase del evento posterior no es válida.",
                    "Invalid posterior event phase.")
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return WorkflowEventDispatchResult.Retry(
                "WORKFLOW_EVENT_HANDLER_UNEXPECTED_ERROR",
                "No fue posible ejecutar el evento de workflow. Se reintentará automáticamente.",
                "Unexpected handler error.");
        }
    }

    private async Task<WorkflowEventDispatchResult> ExecuteAfterAsync(
        WorkflowOutboxMessage message,
        CancellationToken cancellationToken)
    {
        var handler = _registry.ResolveAfter(message.HandlerKey);
        return handler is null
            ? WorkflowEventDispatchResult.DeadLetter(
                "WORKFLOW_EVENT_CONFIGURATION_INVALID",
                "El handler posterior configurado no existe o no está registrado.",
                "Missing AfterTransition handler.")
            : await handler.ExecuteAsync(message, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WorkflowEventDispatchResult> ExecuteCompensableAsync(
        WorkflowOutboxMessage message,
        CancellationToken cancellationToken)
    {
        var handler = _registry.ResolveCompensable(message.HandlerKey);
        return handler is null
            ? WorkflowEventDispatchResult.DeadLetter(
                "WORKFLOW_EVENT_CONFIGURATION_INVALID",
                "El handler compensable configurado no existe o no está registrado.",
                "Missing compensable handler.")
            : await handler.ExecuteAsync(message, cancellationToken).ConfigureAwait(false);
    }
}
