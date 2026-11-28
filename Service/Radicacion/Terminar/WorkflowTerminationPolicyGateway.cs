using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;
using MiApp.Services.Service.Workflow.Terminar;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Terminar;

public interface IWorkflowManagedDestinationPolicyResolver
{
    /// <summary>Prepara el destino gestionado conservando la autorización y las causas de rechazo observadas.</summary>
    /// <param name="request">Contexto autorizado de Radicación y modalidad solicitada.</param>
    /// <param name="identity">Identidad Workflow autorizada para la consulta.</param>
    /// <param name="task">Estado único y elegible de la tarea.</param>
    /// <param name="cancellationToken">Cancelación propagada a los lectores compartidos.</param>
    /// <returns>Política preparada o rechazo compatible con diagnóstico interno opcional.</returns>
    Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request, WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task, CancellationToken cancellationToken);
}

public sealed class UnavailableWorkflowManagedDestinationPolicyResolver : IWorkflowManagedDestinationPolicyResolver
{
    /// <summary>Conserva el rechazo seguro de la capacidad gestionada que aún no está configurada.</summary>
    /// <param name="request">Contexto de la política solicitado por el servidor.</param>
    /// <param name="identity">Identidad autorizada del actor.</param>
    /// <param name="task">Estado de tarea consultado.</param>
    /// <param name="cancellationToken">Cancelación que debe propagarse.</param>
    /// <returns>Rechazo histórico con el motivo de capacidad no configurada.</returns>
    public Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request, WorkflowPreviewIdentity identity,
        WorkflowPreviewTaskRow task, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new WorkflowTerminationPolicyResolution
        {
            Success = false, ErrorCode = RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable,
            Diagnostic = new(RadicationCompletionPolicyFailure.GatewayUnavailable)
        });
    }
}

/// <summary>Autoriza la tarea y prepara referencias de política sin modificar datos de negocio.</summary>
/// <param name="authorizationService">Resolución autorizada de identidad Workflow.</param>
/// <param name="taskRepository">Lecturas vigentes de tarea activa o seleccionada según modalidad.</param>
/// <param name="radicacionRepository">Validación de la relación DA a Workflow.</param>
/// <param name="managedDestinationResolver">Preparación compartida del destino gestionado.</param>
/// <param name="logger">Registro estructurado sin mensajes crudos ni datos de destino.</param>
public sealed class WorkflowTerminationPolicyGateway(
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowTaskPreviewRepository taskRepository,
    IWorkflowRadicacionPreparationRepository radicacionRepository,
    IWorkflowManagedDestinationPolicyResolver managedDestinationResolver,
    ILogger<WorkflowTerminationPolicyGateway> logger) : IWorkflowTerminationPolicyGateway
{
    private const int SelectableRadicacionState = 0;

    /// <summary>Conserva condición y causa de cada lectura al resolver la política Workflow autorizada.</summary>
    /// <param name="request">Contexto confiable recibido del servicio de Radicación.</param>
    /// <param name="cancellationToken">Cancelación propagada entre lectores y resolvedores.</param>
    /// <returns>Resolución completa o rechazo compatible con diagnóstico interno tipado.</returns>
    public async Task<WorkflowTerminationPolicyResolution> ResolveAsync(
        WorkflowTerminationPolicyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        var timer = Stopwatch.StartNew();
        if (!ValidarContextoPoliticaWorkflow(request))
            return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive,
                new(RadicationCompletionPolicyFailure.WorkflowContextInvalid), timer.ElapsedMilliseconds);

        var origin = RadicationCompletionPolicyOperation.WorkflowAuthorization;
        var operation = WorkflowFailureOperation.ReadIdentity;
        try
        {
            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized || authorization.Identity is null)
            {
                var reason = authorization.Status switch
                {
                    WorkflowPreviewAuthorizationStatus.ConfigurationIncomplete => RadicationCompletionPolicyFailure.IdentityConfigurationInvalid,
                    WorkflowPreviewAuthorizationStatus.UnexpectedFailure => RadicationCompletionPolicyFailure.IdentityReadFailed,
                    _ => RadicationCompletionPolicyFailure.IdentityUnavailable
                };
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.AccessDenied,
                    new(reason, authorization.Diagnostic, Origin: origin), timer.ElapsedMilliseconds);
            }
            var identity = authorization.Identity;
            if (identity.ManagementUserId != request.IdUsuarioGestion ||
                !string.Equals(identity.WorkflowAlias, request.DefaultWorkflowAlias!.Trim(), StringComparison.OrdinalIgnoreCase))
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.AccessDenied,
                    new(RadicationCompletionPolicyFailure.IdentityMismatch), timer.ElapsedMilliseconds);

            origin = RadicationCompletionPolicyOperation.WorkflowTask;
            operation = WorkflowFailureOperation.ReadTask;
            var tasks = request.Mode == RadicationCompletionMode.WorkflowManagedDestination
                ? await taskRepository.FindActiveAsync(request.IdTareaWorkflow, identity.WorkflowAlias, cancellationToken).ConfigureAwait(false)
                : await taskRepository.FindSelectedActiveAsync(request.IdTareaWorkflow, identity.WorkflowAlias, cancellationToken).ConfigureAwait(false);
            if (tasks.Count != 1)
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive,
                    new(tasks.Count == 0 ? RadicationCompletionPolicyFailure.TaskLookupEmpty
                        : RadicationCompletionPolicyFailure.TaskLookupAmbiguous), timer.ElapsedMilliseconds);
            var task = tasks[0];
            var owner = ResolverPropietarioEfectivo(task);
            if (owner is null || owner.Value != identity.WorkflowUserId)
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.AccessDenied,
                    new(owner is null ? RadicationCompletionPolicyFailure.TaskOwnerInconsistent
                        : RadicationCompletionPolicyFailure.TaskOwnerDenied), timer.ElapsedMilliseconds);
            if (task.TaskId != request.IdTareaWorkflow || task.StateId <= 0 || task.RouteId <= 0 || task.ActivityId <= 0)
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive,
                    new(RadicationCompletionPolicyFailure.TaskStructureInvalid), timer.ElapsedMilliseconds);

            origin = RadicationCompletionPolicyOperation.RadicationLink;
            operation = WorkflowFailureOperation.ReadRadicacion;
            var radicacion = await radicacionRepository.ResolveAsync(true, request.IdTareaWorkflow,
                SelectableRadicacionState, SelectableRadicacionState, request.DefaultRadicacionAlias,
                cancellationToken).ConfigureAwait(false);
            if (radicacion.Status != WorkflowRadicacionPreparationStatus.Ready || radicacion.Transition is null ||
                radicacion.Transition.RadicacionStateId != request.IdEstadoRadicado ||
                radicacion.Transition.WorkflowTaskId != request.IdTareaWorkflow)
            {
                var cause = radicacion.Status switch
                {
                    WorkflowRadicacionPreparationStatus.Missing => WorkflowFailureCause.RadicacionLinkMissing,
                    WorkflowRadicacionPreparationStatus.Ambiguous => WorkflowFailureCause.RadicacionLinkAmbiguous,
                    _ => WorkflowFailureCause.Unknown
                };
                return RechazarPoliticaWorkflow(request, RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive,
                    new(RadicationCompletionPolicyFailure.RadicationWorkflowLinkInvalid,
                        cause == WorkflowFailureCause.Unknown ? null : new(operation, cause), Origin: origin),
                    timer.ElapsedMilliseconds);
            }

            if (request.Mode == RadicationCompletionMode.WorkflowManagedDestination)
            {
                origin = RadicationCompletionPolicyOperation.ManagedDestination;
                operation = WorkflowFailureOperation.ReadDestination;
                var managed = await managedDestinationResolver.ResolveAsync(request, identity, task, cancellationToken).ConfigureAwait(false);
                return managed.Success
                    ? CompletarPoliticaWorkflow(request, managed, "managed_destination.ready", timer.ElapsedMilliseconds)
                    : RechazarPoliticaWorkflow(request,
                        managed.ErrorCode ?? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable,
                        managed.Diagnostic ?? new(RadicationCompletionPolicyFailure.DependencyFailed, Origin: origin),
                        timer.ElapsedMilliseconds);
            }

            var taskId = request.IdTareaWorkflow.ToString(CultureInfo.InvariantCulture);
            return CompletarPoliticaWorkflow(request, new WorkflowTerminationPolicyResolution
            {
                Success = true, TaskId = taskId, TokenVersion = task.StateId,
                TransitionsPreviewUri = $"/api/workflow/tareas/{taskId}/transiciones"
            }, "connector_preview.ready", timer.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            var observedOrigin = exception is WorkflowManagedDestinationRepositoryException repositoryException
                ? ResolverOperacionLecturaGestionada(repositoryException.Stage) : origin;
            var code = request.Mode == RadicationCompletionMode.WorkflowManagedDestination
                ? RadicationCompletionPolicyErrorCatalog.ManagedDestinationUnavailable
                : RadicationCompletionPolicyErrorCatalog.WorkflowTaskNotActive;
            return RechazarPoliticaWorkflow(request, code,
                new(RadicationCompletionPolicyFailure.DependencyFailed,
                    WorkflowTerminationDiagnostics.FromException(exception, operation), Origin: observedOrigin),
                timer.ElapsedMilliseconds);
        }
    }

    /// <summary>Valida los mismos requisitos estructurales del gateway sin consultar ni mutar datos.</summary>
    /// <param name="request">Contexto confiable de la política.</param>
    /// <returns>Verdadero si el contexto satisface las condiciones vigentes para un modo Workflow.</returns>
    private static bool ValidarContextoPoliticaWorkflow(WorkflowTerminationPolicyRequest request) =>
        request.IdEstadoRadicado > 0 && request.EstadoRadicacion == SelectableRadicacionState &&
        request.IdTareaWorkflow > 0 && request.IdPlantilla > 0 && request.IdTipoDocEntrante > 0 &&
        request.IdUsuarioGestion > 0 && !string.IsNullOrWhiteSpace(request.DefaultRadicacionAlias) &&
        !string.IsNullOrWhiteSpace(request.DefaultWorkflowAlias) && !string.IsNullOrWhiteSpace(request.RequestId) &&
        request.Mode is RadicationCompletionMode.WorkflowConnectorSelection or RadicationCompletionMode.WorkflowManagedDestination;

    /// <summary>Resuelve la asignación efectiva sin relajar conflictos entre usuario de flujo y usuario de ruta.</summary>
    /// <param name="task">Estado de tarea leído con filtros vigentes.</param>
    /// <returns>Propietario único o nulo cuando no existe una asignación consistente.</returns>
    private static int? ResolverPropietarioEfectivo(WorkflowPreviewTaskRow task)
    {
        if (task.FlowWorkflowUserId > 0)
            return task.WorkflowUserId is > 0 && task.WorkflowUserId.Value != task.FlowWorkflowUserId
                ? null : task.FlowWorkflowUserId;
        return task.WorkflowUserId is > 0 ? task.WorkflowUserId.Value : null;
    }

    /// <summary>Proyecta únicamente etapas de repositorio gestionado reconocidas por el dominio.</summary>
    /// <param name="stage">Etapa interna controlada del lector que falló.</param>
    /// <returns>Operación tipada, sin publicar una cadena arbitraria.</returns>
    private static RadicationCompletionPolicyOperation ResolverOperacionLecturaGestionada(string stage) => stage switch
    {
        "radicacion" => RadicationCompletionPolicyOperation.RadicationLink,
        "response" => RadicationCompletionPolicyOperation.ManagedResponse,
        "approval" => RadicationCompletionPolicyOperation.ManagedApproval,
        _ => RadicationCompletionPolicyOperation.ManagedDestination
    };

    /// <summary>Registra una preparación correcta sin incluir token, destino ni DTO completo.</summary>
    /// <param name="request">Contexto con correlación y actor ya resueltos.</param>
    /// <param name="resolution">Resolución declarativa que se entrega intacta.</param>
    /// <param name="stage">Etapa controlada de preparación completada.</param>
    /// <param name="durationMs">Tiempo transcurrido de la resolución.</param>
    /// <returns>La misma resolución exitosa.</returns>
    private WorkflowTerminationPolicyResolution CompletarPoliticaWorkflow(
        WorkflowTerminationPolicyRequest request, WorkflowTerminationPolicyResolution resolution,
        string stage, long durationMs)
    {
        logger.LogInformation(
            "Workflow policy gateway completed. requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} metaStatus={MetaStatus} durationMs={DurationMs}",
            request.RequestId, request.IdUsuarioGestion, stage, "prepare-workflow-policy", "success", durationMs);
        return resolution;
    }

    /// <summary>Registra y devuelve el mismo motivo tipado, sin perderlo al construir el rechazo público.</summary>
    /// <param name="request">Contexto autorizado que aporta correlación y actor.</param>
    /// <param name="code">Código público compatible del gateway.</param>
    /// <param name="diagnostic">Condición y causa técnica observadas.</param>
    /// <param name="durationMs">Duración de la resolución fallida.</param>
    /// <returns>Rechazo con diagnóstico interno disponible para el remapeo del servicio.</returns>
    private WorkflowTerminationPolicyResolution RechazarPoliticaWorkflow(
        WorkflowTerminationPolicyRequest request, string code,
        RadicationCompletionPolicyDiagnostic diagnostic, long durationMs)
    {
        var metadata = RadicationCompletionPolicyErrorResponseFactory.ProyectarDiagnostico(diagnostic);
        logger.LogWarning(
            "Workflow policy gateway rejected. requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} technicalCode={TechnicalCode} metaStatus={MetaStatus} durationMs={DurationMs}",
            request.RequestId, request.IdUsuarioGestion, metadata["Stage"], metadata["Operation"],
            code, metadata["TechnicalCode"], "rejected", durationMs);
        return new() { Success = false, ErrorCode = code, Diagnostic = diagnostic };
    }
}
