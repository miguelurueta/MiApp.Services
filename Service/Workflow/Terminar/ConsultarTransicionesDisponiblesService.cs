using System.Diagnostics;
using AutoMapper;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Workflow.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowPreviewServiceStatus
{
    Success = 1,
    InvalidTaskId = 2,
    AccessDenied = 3,
    TaskNotFoundOrInactive = 4,
    ConfigurationIncomplete = 5,
    UnexpectedFailure = 6,
    ConcurrencyConflict = 7
}

public sealed record WorkflowPreviewServiceResult(
    WorkflowPreviewServiceStatus Status,
    WorkflowTransitionPreviewDto? Data = null)
{
    public bool IsSuccess => Status == WorkflowPreviewServiceStatus.Success && Data is not null;
}

public interface IConsultarTransicionesDisponiblesService
{
    Task<WorkflowPreviewServiceResult> ConsultarAsync(long idTarea, CancellationToken cancellationToken);
}

public sealed class ConsultarTransicionesDisponiblesService(
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowTaskPreviewRepository taskRepository,
    ITransitionConnectorResolver connectorResolver,
    IMapper mapper,
    ILogger<ConsultarTransicionesDisponiblesService> logger)
    : IConsultarTransicionesDisponiblesService
{
    public async Task<WorkflowPreviewServiceResult> ConsultarAsync(
        long idTarea,
        CancellationToken cancellationToken)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (idTarea <= 0)
                return Result(WorkflowPreviewServiceStatus.InvalidTaskId, idTarea, timer);

            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized || authorization.Identity is null)
            {
                var status = authorization.Status switch
                {
                    WorkflowPreviewAuthorizationStatus.ConfigurationIncomplete => WorkflowPreviewServiceStatus.ConfigurationIncomplete,
                    WorkflowPreviewAuthorizationStatus.UnexpectedFailure => WorkflowPreviewServiceStatus.UnexpectedFailure,
                    _ => WorkflowPreviewServiceStatus.AccessDenied
                };
                return Result(status, idTarea, timer);
            }

            var identity = authorization.Identity;
            var tasks = await taskRepository
                .FindSelectedActiveAsync(idTarea, identity.WorkflowAlias, cancellationToken)
                .ConfigureAwait(false);
            if (tasks.Count == 0)
                return Result(WorkflowPreviewServiceStatus.TaskNotFoundOrInactive, idTarea, timer, identity.ManagementUserId);
            if (tasks.Count != 1)
                return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);

            var task = tasks[0];
            var owner = EffectiveOwner(task);
            if (owner is null || owner.Value != identity.WorkflowUserId)
                return Result(WorkflowPreviewServiceStatus.AccessDenied, idTarea, timer, identity.ManagementUserId);
            if (task.StateId <= 0 || task.RouteId <= 0 || task.ActivityId <= 0 || string.IsNullOrWhiteSpace(task.RouteName)
                || string.IsNullOrWhiteSpace(task.ActivityName))
                return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);

            var selection = await connectorResolver.ResolveSelectionAsync(new TransitionResolutionContext(
                task.TaskId, identity.WorkflowUserId, task.RouteId, task.ActivityId,
                task.FlowId > 0 ? task.FlowActivityId : null, task.FlowId,
                identity.WorkflowGroupId, identity.WorkflowAlias)
                { StateId = task.StateId, RouteName = task.RouteName }, cancellationToken).ConfigureAwait(false);
            if (selection.Status != TransitionConnectorSelectionStatus.Success)
                return Result(selection.Status switch
                {
                    TransitionConnectorSelectionStatus.AccessDenied => WorkflowPreviewServiceStatus.AccessDenied,
                    TransitionConnectorSelectionStatus.TaskNotFoundOrInactive => WorkflowPreviewServiceStatus.TaskNotFoundOrInactive,
                    TransitionConnectorSelectionStatus.UnexpectedFailure => WorkflowPreviewServiceStatus.UnexpectedFailure,
                    TransitionConnectorSelectionStatus.ConcurrencyConflict => WorkflowPreviewServiceStatus.ConcurrencyConflict,
                    _ => WorkflowPreviewServiceStatus.ConfigurationIncomplete
                }, idTarea, timer, identity.ManagementUserId);
            var connectors = selection.Connectors.Select(Project).ToArray();
            var response = new WorkflowTransitionPreviewDto
            {
                IdTarea = task.TaskId,
                EstadoTarea = "Activa",
                TokenVersion = task.StateId,
                RutaEfectiva = new WorkflowEffectiveRouteDto
                {
                    IdRuta = task.RouteId,
                    NombreRuta = task.RouteName,
                    IdActividadActual = task.ActivityId,
                    NombreActividadActual = task.ActivityName
                },
                Transiciones = connectors.Select(mapper.Map<WorkflowTransitionConnectorDto>).ToArray()
            };

            logger.LogInformation(
                "Workflow preview completed. stage={Stage} usuarioId={UsuarioId} idTarea={IdTarea} durationMs={DurationMs} metaStatus={MetaStatus}",
                "preview.complete", identity.ManagementUserId, idTarea, timer.ElapsedMilliseconds, "success");
            return new(WorkflowPreviewServiceStatus.Success, response);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Workflow preview failed. stage={Stage} idTarea={IdTarea} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
                "preview.unexpected", idTarea, timer.ElapsedMilliseconds,
                "WORKFLOW_PREVIEW_UNEXPECTED_ERROR", "unexpected_error");
            return new(WorkflowPreviewServiceStatus.UnexpectedFailure);
        }
    }

    private WorkflowPreviewServiceResult Result(
        WorkflowPreviewServiceStatus status,
        long taskId,
        Stopwatch timer,
        int? managementUserId = null)
    {
        logger.LogWarning(
            "Workflow preview rejected. stage={Stage} usuarioId={UsuarioId} idTarea={IdTarea} durationMs={DurationMs} errorCode={ErrorCode} metaStatus={MetaStatus}",
            "preview.validation", managementUserId, taskId, timer.ElapsedMilliseconds,
            status.ToString(), status.ToString());
        return new(status);
    }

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

    private static WorkflowPreviewConnector Project(ResolvedTransitionConnector connector)
    {
        var rules = connector.Rules;
        var requirements = new List<WorkflowPreviewRequirement>();
        Add(requirements, rules.RequiresAuthorization, "AUTHORIZATION_REQUIRED", "Requiere autorizacion configurada.");
        Add(requirements, rules.RequiresDigitalSignatureAuthorization, "DIGITAL_SIGNATURE_AUTHORIZATION_REQUIRED", "Requiere autorizacion con firma digital.");
        Add(requirements, rules.CopiesStructure, "COPY_STRUCTURE_CONFIGURED", "Copia de estructura configurada.");
        Add(requirements, rules.AssignsCaseFile, "CASE_FILE_ASSIGNMENT_CONFIGURED", "Asignacion de expediente configurada.");
        Add(requirements, rules.RequiresDigitalSignature, "DIGITAL_SIGNATURE_REQUIRED", "Requiere firma digital.");
        Add(requirements, rules.ValidatesBalancing, "BALANCING_VALIDATION_REQUIRED", "Requiere validacion de balanceo.");
        Add(requirements, rules.EmailNotificationEnabled, "EMAIL_NOTIFICATION_CONFIGURED", "Notificacion por correo configurada.");
        if (connector.Source == ConnectorSource.Flujo)
            Add(requirements, rules.CopiesCompleteStructure, "COMPLETE_STRUCTURE_COPY_CONFIGURED", "Copia total de estructura configurada.");
        return new(connector.Id, connector.Source, connector.DestinationActivityId,
            connector.DestinationActivityName!, requirements);
    }

    private static void Add(List<WorkflowPreviewRequirement> values, bool? enabled, string code, string description)
    {
        if (enabled == true) values.Add(new(code, description));
    }
}