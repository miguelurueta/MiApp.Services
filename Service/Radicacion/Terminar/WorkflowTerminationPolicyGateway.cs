using System.Globalization;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;
using MiApp.Services.Service.Workflow.Terminar;

namespace MiApp.Services.Service.Radicacion.Terminar;

public interface IWorkflowManagedDestinationPolicyResolver
{
    Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request,
        WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task,
        CancellationToken cancellationToken);
}

public sealed class UnavailableWorkflowManagedDestinationPolicyResolver
    : IWorkflowManagedDestinationPolicyResolver
{
    public Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request,
        WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Failure(RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable));
    }

    private static WorkflowTerminationPolicyResolution Failure(string code) => new()
    {
        Success = false,
        ErrorCode = code
    };
}

public sealed class WorkflowTerminationPolicyGateway(
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowTaskPreviewRepository taskRepository,
    IWorkflowRadicacionPreparationRepository radicacionRepository,
    IWorkflowManagedDestinationPolicyResolver managedDestinationResolver,
    ILogger<WorkflowTerminationPolicyGateway> logger)
    : IWorkflowTerminationPolicyGateway
{
    private const int SelectableRadicacionState = 0;

    public async Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!IsStructurallyValid(request))
            return Reject(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, "request.invalid");

        var stage = "authorization.resolve";
        try
        {
            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized
                || authorization.Identity is null)
            {
                return Reject(request, RadicationCompletionPolicyErrorCatalog.AccessDenied, "authorization.denied");
            }

            var identity = authorization.Identity;
            if (identity.ManagementUserId != request.IdUsuarioGestion
                || !string.Equals(
                    identity.WorkflowAlias,
                    request.DefaultWorkflowAlias!.Trim(),
                    StringComparison.OrdinalIgnoreCase))
            {
                return Reject(request, RadicationCompletionPolicyErrorCatalog.AccessDenied, "authorization.mismatch");
            }

            stage = "task.resolve";
            var tasks = request.Mode == RadicationCompletionMode.WorkflowManagedDestination
                ? await taskRepository.FindActiveAsync(
                    request.IdTareaWorkflow,
                    identity.WorkflowAlias,
                    cancellationToken).ConfigureAwait(false)
                : await taskRepository.FindSelectedActiveAsync(
                    request.IdTareaWorkflow,
                    identity.WorkflowAlias,
                    cancellationToken).ConfigureAwait(false);
            if (tasks.Count != 1)
                return Reject(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, "task.unavailable");

            var task = tasks[0];
            var owner = EffectiveOwner(task);
            if (owner is null || owner.Value != identity.WorkflowUserId)
                return Reject(request, RadicationCompletionPolicyErrorCatalog.AccessDenied, "task.owner_denied");
            if (task.TaskId != request.IdTareaWorkflow || task.StateId <= 0
                || task.RouteId <= 0 || task.ActivityId <= 0)
            {
                return Reject(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, "task.invalid");
            }

            stage = "radicacion.resolve";
            var radicacion = await radicacionRepository.ResolveAsync(
                required: true,
                workflowTaskId: request.IdTareaWorkflow,
                expectedState: SelectableRadicacionState,
                targetState: SelectableRadicacionState,
                radicacionAlias: request.DefaultRadicacionAlias,
                cancellationToken).ConfigureAwait(false);
            if (radicacion.Status != WorkflowRadicacionPreparationStatus.Ready
                || radicacion.Transition is null
                || radicacion.Transition.RadicacionStateId != request.IdEstadoRadicado
                || radicacion.Transition.WorkflowTaskId != request.IdTareaWorkflow)
            {
                return Reject(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive, "radicacion.mismatch");
            }

            if (request.Mode == RadicationCompletionMode.WorkflowManagedDestination)
            {
                stage = "managed_destination.resolve";
                var managed = await managedDestinationResolver.ResolveAsync(
                    request,
                    identity,
                    task,
                    cancellationToken).ConfigureAwait(false);
                return managed.Success
                    ? Complete(request, managed, "managed_destination.ready")
                    : Reject(
                        request,
                        managed.ErrorCode ?? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable,
                        "managed_destination.unavailable");
            }

            var taskId = request.IdTareaWorkflow.ToString(CultureInfo.InvariantCulture);
            return Complete(request, new WorkflowTerminationPolicyResolution
            {
                Success = true,
                TaskId = taskId,
                TokenVersion = task.StateId,
                TransitionsPreviewUri = $"/api/workflow/tareas/{taskId}/transiciones"
            }, "connector_preview.ready");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            var failureStage = exception is WorkflowManagedDestinationRepositoryException repositoryException
                ? $"{stage}.{repositoryException.Stage}"
                : stage;
            logger.LogError(
                "Workflow policy gateway failed. requestId={RequestId} usuarioId={UsuarioId} stage={Stage} errorCode={ErrorCode} exceptionType={ExceptionType}",
                request.RequestId,
                request.IdUsuarioGestion,
                failureStage,
                RadicationCompletionPolicyErrorCatalog.Unexpected,
                exception.GetType().Name);
            return Failure(request.Mode == RadicationCompletionMode.WorkflowManagedDestination
                ? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable
                : RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive);
        }
    }

    private static bool IsStructurallyValid(WorkflowTerminationPolicyRequest request) =>
        request.IdEstadoRadicado > 0
        && request.EstadoRadicacion == SelectableRadicacionState
        && request.IdTareaWorkflow > 0
        && request.IdPlantilla > 0
        && request.IdTipoDocEntrante > 0
        && request.IdUsuarioGestion > 0
        && !string.IsNullOrWhiteSpace(request.DefaultRadicacionAlias)
        && !string.IsNullOrWhiteSpace(request.DefaultWorkflowAlias)
        && !string.IsNullOrWhiteSpace(request.RequestId)
        && request.Mode is RadicationCompletionMode.WorkflowConnectorSelection
            or RadicationCompletionMode.WorkflowManagedDestination;

    private static int? EffectiveOwner(WorkflowPreviewTaskRow task)
    {
        if (task.FlowWorkflowUserId > 0)
        {
            if (task.WorkflowUserId is > 0 && task.WorkflowUserId.Value != task.FlowWorkflowUserId)
                return null;
            return task.FlowWorkflowUserId;
        }

        return task.WorkflowUserId is > 0 ? task.WorkflowUserId.Value : null;
    }

    private WorkflowTerminationPolicyResolution Complete(
        WorkflowTerminationPolicyRequest request,
        WorkflowTerminationPolicyResolution resolution,
        string stage)
    {
        logger.LogInformation(
            "Workflow policy gateway completed. requestId={RequestId} usuarioId={UsuarioId} stage={Stage} metaStatus={MetaStatus}",
            request.RequestId,
            request.IdUsuarioGestion,
            stage,
            "success");
        return resolution;
    }

    private WorkflowTerminationPolicyResolution Reject(
        WorkflowTerminationPolicyRequest request,
        string code,
        string stage)
    {
        logger.LogWarning(
            "Workflow policy gateway rejected. requestId={RequestId} usuarioId={UsuarioId} stage={Stage} errorCode={ErrorCode} metaStatus={MetaStatus}",
            request.RequestId,
            request.IdUsuarioGestion,
            stage,
            code,
            "rejected");
        return Failure(code);
    }

    private static WorkflowTerminationPolicyResolution Failure(string code) => new()
    {
        Success = false,
        ErrorCode = code
    };
}
