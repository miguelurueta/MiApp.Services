using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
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
    UnexpectedFailure = 6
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
    IWorkflowConnectorPreviewRepository connectorRepository,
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
            if (task.RouteId <= 0 || task.ActivityId <= 0 || string.IsNullOrWhiteSpace(task.RouteName)
                || string.IsNullOrWhiteSpace(task.ActivityName))
                return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);

            var sources = await taskRepository
                .ResolveConnectorSourceAsync(idTarea, task.RouteName, identity.WorkflowAlias, cancellationToken)
                .ConfigureAwait(false);
            if (sources.Count != 1 || sources[0].FlowId < 0)
                return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);

            IReadOnlyList<WorkflowPreviewConnector> connectors;
            if (sources[0].FlowId > 0)
            {
                if (task.FlowActivityId <= 0)
                    return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);
                var rows = await connectorRepository.FindFlowAsync(
                    sources[0].FlowId,
                    task.FlowActivityId,
                    identity.WorkflowUserId,
                    identity.WorkflowAlias,
                    cancellationToken).ConfigureAwait(false);
                if (!TryMap(rows, ConnectorSource.Flujo, out connectors))
                    return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);
            }
            else
            {
                var rows = await connectorRepository.FindRouteAsync(
                    task.RouteId,
                    task.ActivityId,
                    identity.WorkflowGroupId,
                    identity.WorkflowAlias,
                    cancellationToken).ConfigureAwait(false);
                if (!TryMap(rows, ConnectorSource.Ruta, out connectors))
                    return Result(WorkflowPreviewServiceStatus.ConfigurationIncomplete, idTarea, timer, identity.ManagementUserId);
            }

            var response = new WorkflowTransitionPreviewDto
            {
                IdTarea = task.TaskId,
                EstadoTarea = "Activa",
                TokenVersion = CreateOpaqueToken(task),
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

    private static bool TryMap<T>(
        IReadOnlyList<T> rows,
        ConnectorSource source,
        out IReadOnlyList<WorkflowPreviewConnector> connectors)
        where T : WorkflowPreviewConnectorRow
    {
        connectors = [];
        if (rows.GroupBy(static row => row.ConnectorId).Any(static group => group.Count() != 1))
            return false;

        var mapped = new List<WorkflowPreviewConnector>(rows.Count);
        foreach (var row in rows)
        {
            if (row.ConnectorId <= 0 || row.DestinationActivityId <= 0
                || string.IsNullOrWhiteSpace(row.DestinationActivityName) || !HasBinaryFlags(row))
                return false;

            var requirements = new List<WorkflowPreviewRequirement>();
            Add(requirements, row.RequiresAuthorization, "AUTHORIZATION_REQUIRED", "Requiere autorizacion configurada.");
            Add(requirements, row.RequiresDigitalSignatureAuthorization, "DIGITAL_SIGNATURE_AUTHORIZATION_REQUIRED", "Requiere autorizacion con firma digital.");
            Add(requirements, row.CopiesStructure, "COPY_STRUCTURE_CONFIGURED", "Copia de estructura configurada.");
            Add(requirements, row.AssignsCaseFile, "CASE_FILE_ASSIGNMENT_CONFIGURED", "Asignacion de expediente configurada.");
            Add(requirements, row.RequiresDigitalSignature, "DIGITAL_SIGNATURE_REQUIRED", "Requiere firma digital.");
            Add(requirements, row.ValidatesBalancing, "BALANCING_VALIDATION_REQUIRED", "Requiere validacion de balanceo.");
            Add(requirements, row.SendsEmail, "EMAIL_NOTIFICATION_CONFIGURED", "Notificacion por correo configurada.");
            if (row is WorkflowPreviewFlowConnectorRow flow)
                Add(requirements, flow.CopiesCompleteStructure, "COMPLETE_STRUCTURE_COPY_CONFIGURED", "Copia total de estructura configurada.");

            mapped.Add(new WorkflowPreviewConnector(
                row.ConnectorId,
                source,
                row.DestinationActivityId,
                row.DestinationActivityName.Trim(),
                requirements));
        }

        connectors = mapped.OrderBy(static value => value.DestinationActivityName, StringComparer.Ordinal)
            .ThenBy(static value => value.ConnectorId).ToArray();
        return true;
    }

    private static bool HasBinaryFlags(WorkflowPreviewConnectorRow row)
    {
        var flags = new[]
        {
            row.SendsEmail, row.RequiresAuthorization, row.RequiresDigitalSignatureAuthorization,
            row.CopiesStructure, row.AssignsCaseFile, row.RequiresDigitalSignature, row.ValidatesBalancing
        };
        if (flags.Any(static value => value is not (0 or 1))) return false;
        return row is not WorkflowPreviewFlowConnectorRow flow || flow.CopiesCompleteStructure is 0 or 1;
    }

    private static void Add(List<WorkflowPreviewRequirement> values, int enabled, string code, string description)
    {
        if (enabled == 1) values.Add(new(code, description));
    }

    private static string CreateOpaqueToken(WorkflowPreviewTaskRow task)
    {
        var value = Encoding.UTF8.GetBytes($"v1:{task.StateId}:{task.TaskId}:{task.RouteId}:{task.ActivityId}");
        return Convert.ToHexStringLower(SHA256.HashData(value));
    }
}
