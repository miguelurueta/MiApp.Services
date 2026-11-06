using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public interface ITransitionConnectorResolver
{
    Task<TransitionConnectorSelectionResult> ResolveSelectionAsync(TransitionResolutionContext context, CancellationToken cancellationToken);
    Task<IReadOnlyList<ResolvedTransitionConnector>> ResolveAsync(TransitionResolutionContext context, CancellationToken cancellationToken);
}

/// <summary>Resuelve conectores autorizados y acredita la separación entre actividad operativa y nodo virtual.</summary>
/// <param name="repository">Lectura canónica de conectores Ruta/Flujo.</param>
/// <param name="authorizationService">Identidad y grupo efectivos de la sesión.</param>
/// <param name="taskRepository">Estado seleccionado y metadatos persistidos del nodo.</param>
/// <param name="validadorActividadVirtual">Acreditación de discrepancias virtuales; su ausencia mantiene el rechazo seguro.</param>
public sealed class TransitionConnectorResolver(
    ITransitionConnectorRepository repository,
    IWorkflowPreviewAuthorizationService authorizationService,
    IWorkflowTaskPreviewRepository taskRepository,
    IValidadorActividadVirtualOrigenWorkflow? validadorActividadVirtual = null) : ITransitionConnectorResolver
{
    public async Task<IReadOnlyList<ResolvedTransitionConnector>> ResolveAsync(
        TransitionResolutionContext context, CancellationToken cancellationToken)
    {
        var result = await ResolveSelectionAsync(context, cancellationToken).ConfigureAwait(false);
        if (result.Status == TransitionConnectorSelectionStatus.UnexpectedFailure)
        {
            var diagnostic = result.Diagnostic ?? new WorkflowTerminationDiagnostic(WorkflowFailureOperation.ReadConnectors);
            throw new WorkflowPersistenceFailureException(diagnostic.Operation, failureCause: diagnostic.Cause);
        }
        return result.Status == TransitionConnectorSelectionStatus.Success ? result.Connectors : [];
    }

    /// <summary>Valida estado, actor y origen configurado antes de consultar los conectores disponibles.</summary>
    /// <param name="context">Contexto operativo que será contrastado con datos persistidos.</param>
    /// <param name="cancellationToken">Cancelación de autorización y consultas.</param>
    /// <returns>Selección canónica o categoría de rechazo compatible, con diagnóstico tipado si está disponible.</returns>
    public async Task<TransitionConnectorSelectionResult> ResolveSelectionAsync(
        TransitionResolutionContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.TaskId <= 0 || context.UserId <= 0 || context.RouteId <= 0
            || context.SourceActivityId <= 0 || context.WorkflowId is < 0)
            return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);

        try
        {
            var authorization = await authorizationService.ResolveAsync(cancellationToken).ConfigureAwait(false);
            if (authorization.Status != WorkflowPreviewAuthorizationStatus.Authorized)
                return Failure(authorization.Status switch
                {
                    WorkflowPreviewAuthorizationStatus.Denied => TransitionConnectorSelectionStatus.AccessDenied,
                    WorkflowPreviewAuthorizationStatus.ConfigurationIncomplete => TransitionConnectorSelectionStatus.ConfigurationIncomplete,
                    _ => TransitionConnectorSelectionStatus.UnexpectedFailure
                }) with { Diagnostic = authorization.Diagnostic };
            var identity = authorization.Identity;
            if (identity is null || identity.ManagementUserId <= 0 || identity.WorkflowUserId <= 0
                || identity.WorkflowGroupId <= 0 || identity.WorkflowRouteId <= 0
                || string.IsNullOrWhiteSpace(identity.WorkflowAlias))
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            if (context.UserId != identity.WorkflowUserId
                || !string.Equals(context.WorkflowAlias, identity.WorkflowAlias, StringComparison.Ordinal))
                return Failure(TransitionConnectorSelectionStatus.AccessDenied);

            var tasks = await taskRepository.FindSelectedActiveAsync(
                context.TaskId, identity.WorkflowAlias, cancellationToken).ConfigureAwait(false);
            if (tasks.Count == 0)
                return Failure(TransitionConnectorSelectionStatus.TaskNotFoundOrInactive);
            if (tasks.Count != 1)
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            var task = tasks[0];
            var owner = task.FlowWorkflowUserId > 0
                ? task.WorkflowUserId is > 0 && task.WorkflowUserId != task.FlowWorkflowUserId
                    ? (int?)null : task.FlowWorkflowUserId
                : task.WorkflowUserId is > 0 ? task.WorkflowUserId : null;
            if (owner != identity.WorkflowUserId)
                return Failure(TransitionConnectorSelectionStatus.AccessDenied);
            if (task.TaskId != context.TaskId)
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            if (context.StateId > 0 && context.StateId != task.StateId)
                return Failure(TransitionConnectorSelectionStatus.ConcurrencyConflict);
            if (task.StateId <= 0 || task.RouteId <= 0 || task.ActivityId <= 0
                || task.FlowId is null or < 0 || (task.FlowId > 0 && task.FlowActivityId <= 0)
                || string.IsNullOrWhiteSpace(task.RouteName)
                || !System.Text.RegularExpressions.Regex.IsMatch(task.RouteName, "^[A-Za-z_][A-Za-z0-9_]*$"))
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            if (task.RouteId != context.RouteId || task.ActivityId != context.SourceActivityId
                || task.FlowId != context.WorkflowId.GetValueOrDefault()
                || (task.FlowId > 0 && task.FlowActivityId != context.SourceFlowActivityId))
                return Failure(TransitionConnectorSelectionStatus.ConcurrencyConflict);
            var sources = await taskRepository.ResolveConnectorSourceAsync(
                task.TaskId, task.RouteName, identity.WorkflowAlias, cancellationToken).ConfigureAwait(false);
            if (sources.Count != 1 || sources[0].FlowId is null or < 0 || sources[0].FlowId != task.FlowId)
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            var actividadConfiguradaOrigen = task.ActivityId;
            if (task.FlowId > 0)
            {
                if (task.FlowActivityId <= 0)
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                var activities = await taskRepository.FindFlowActivityAsync(
                    task.FlowActivityId, identity.WorkflowAlias, cancellationToken).ConfigureAwait(false);
                if (activities.Count != 1 || activities[0].FlowActivityId != task.FlowActivityId
                    || activities[0].FlowId != task.FlowId || activities[0].ActivityId is not > 0)
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                if (activities[0].ActivityId != task.ActivityId
                    && (validadorActividadVirtual is null || !await validadorActividadVirtual.ValidarOrigenVirtualAsync(
                        task, activities[0], identity, cancellationToken).ConfigureAwait(false)))
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                actividadConfiguradaOrigen = activities[0].ActivityId!.Value;
            }

            // The effective group comes from the current authenticated relation, never the caller.
            context = context with { EffectiveGroupId = identity.WorkflowGroupId,
                WorkflowId = task.FlowId, SourceFlowActivityId = task.FlowActivityId,
                StateId = task.StateId, RouteName = task.RouteName };
            cancellationToken.ThrowIfCancellationRequested();
            List<ResolvedTransitionConnector> connectors;
            var source = context.WorkflowId is > 0 ? ConnectorSource.Flujo : ConnectorSource.Ruta;
            if (source == ConnectorSource.Flujo)
            {
                if (context.SourceFlowActivityId is not > 0)
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                var flow = await repository.GetFlowConnectorsAsync(context.WorkflowId!.Value,
                    context.SourceFlowActivityId.Value, context.UserId, context.WorkflowAlias, cancellationToken);
                var contextoConfigurado = context with { SourceActivityId = actividadConfiguradaOrigen };
                if (flow.Any(row => !Valid(row, contextoConfigurado)))
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                connectors = flow.Select(MapFlow).ToList();
            }
            else
            {
                var route = await repository.GetRouteConnectorsAsync(context.RouteId,
                    context.SourceActivityId, identity.WorkflowGroupId, context.WorkflowAlias, cancellationToken);
                if (route.Any(row => !Valid(row, context)))
                    return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
                connectors = route.Select(MapRoute).ToList();
            }

            cancellationToken.ThrowIfCancellationRequested();
            var groups = connectors.GroupBy(static c => (c.Source, c.Id)).ToArray();
            if (groups.Any(group => group.Skip(1).Any(value => !Equivalent(group.First(), value))))
                return Failure(TransitionConnectorSelectionStatus.ConfigurationIncomplete);
            var normalized = groups.Select(group => group.First())
                .OrderBy(value => value.DestinationActivityName, StringComparer.Ordinal).ThenBy(value => value.Id).ToArray();
            return new(TransitionConnectorSelectionStatus.Success, source, normalized);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            return Failure(TransitionConnectorSelectionStatus.UnexpectedFailure) with
            { Diagnostic = Errors.WorkflowTerminationDiagnostics.FromException(exception, WorkflowFailureOperation.ReadConnectors) };
        }
    }

    private static TransitionConnectorSelectionResult Failure(TransitionConnectorSelectionStatus status) =>
        new(status, null, []);

    private static ResolvedTransitionConnector MapRoute(RouteTransitionConnectorRecord row) => new(
        row.id_actividades_disponibles_envio, checked((int)row.Listado_Actividades_Workflow_Id_Actividad), checked((int)row.Id_Actividad_Siguiente),
        null, null, null, null, checked((int)row.Prioridad_Actividad), ConnectorSource.Ruta, true, BuildRules(
            row.Estado_evia_correo, row.Estado_soicita_autorizacion, row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo, null, "actividades_disponibles_envio"))
        { DestinationActivityName = row.DestinationActivityName!.Trim() };

    private static ResolvedTransitionConnector MapFlow(FlowTransitionConnectorRecord row) => new(
        row.ID_REGISTRO_ACTIVIDAD_ENVIO, checked((int)row.ID_ACTIVIDAD_FUENTE), row.ID_ACTIVIDAD_DESTINO,
        row.IDENT_ACTIVIDAD_FLUJO_TRAB_FUENTE, row.IDENT_ACTIVIDAD_FLUJO_TRAB_DESTINO, null, null, 0, ConnectorSource.Flujo, true, BuildRules(
            row.Estado_evia_correo, row.Estado_soicita_autorizacion, row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo, row.Estado_copia_estructura_total,
            "wf_registro_conectores_actividades_envio_flujo_trabajo"))
        { DestinationWorkflowUserId = row.ID_USUARIO_WORKFLOW_DESTINO,
          SourceWorkflowUserId = row.ID_USUARIO_WORKFLOW_FUENTE is 0 ? null : row.ID_USUARIO_WORKFLOW_FUENTE,
          DestinationActivityName = row.DestinationActivityName!.Trim() };

    private static bool Binary(params int[] values) => values.All(value => value is 0 or 1);

    private static bool Valid(RouteTransitionConnectorRecord row, TransitionResolutionContext context) =>
        row.id_actividades_disponibles_envio > 0 && row.id_Ruta == context.RouteId
        && row.Listado_Actividades_Workflow_Id_Actividad == context.SourceActivityId
        && row.Id_Actividad_Siguiente is > 0 and <= int.MaxValue && row.Prioridad_Actividad <= int.MaxValue
        && !string.IsNullOrWhiteSpace(row.DestinationActivityName)
        && Binary(row.Estado_evia_correo, row.Estado_soicita_autorizacion,
            row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo);

    private static bool Valid(FlowTransitionConnectorRecord row, TransitionResolutionContext context) =>
        row.ID_REGISTRO_ACTIVIDAD_ENVIO > 0 && row.wf_flujos_trabajo_ID_WF_FLUJOS_TRABAJO == context.WorkflowId
        && row.ID_ACTIVIDAD_FUENTE == context.SourceActivityId && row.ID_ACTIVIDAD_DESTINO > 0
        && row.IDENT_ACTIVIDAD_FLUJO_TRAB_FUENTE == context.SourceFlowActivityId
        && row.IDENT_ACTIVIDAD_FLUJO_TRAB_DESTINO > 0
        && (row.ID_USUARIO_WORKFLOW_FUENTE is null or 0 || row.ID_USUARIO_WORKFLOW_FUENTE == context.UserId)
        && row.ID_USUARIO_WORKFLOW_DESTINO is not < 0
        && !string.IsNullOrWhiteSpace(row.DestinationActivityName)
        && Binary(row.Estado_evia_correo, row.Estado_soicita_autorizacion,
            row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo,
            row.Estado_copia_estructura_total);

    private static bool Equivalent(ResolvedTransitionConnector left, ResolvedTransitionConnector right) =>
        left with { Rules = right.Rules } == right
        && left.Rules with { IndeterminateRules = right.Rules.IndeterminateRules,
            Traceability = right.Rules.Traceability } == right.Rules
        && left.Rules.IndeterminateRules.SetEquals(right.Rules.IndeterminateRules)
        && left.Rules.Traceability.Count == right.Rules.Traceability.Count
        && left.Rules.Traceability.All(pair => right.Rules.Traceability.TryGetValue(pair.Key, out var value)
            && string.Equals(pair.Value, value, StringComparison.Ordinal));

    private static ConnectorRuleSet BuildRules(int emailNotification, int authorization, int signatureAuthorization, int copyStructure, int assignCaseFile,
        int signature, int balancing, int? completeCopy, string sourceTable) => new(
        false, authorization != 0, signatureAuthorization != 0, copyStructure != 0, assignCaseFile != 0, signature != 0,
        balancing != 0, completeCopy.GetValueOrDefault() != 0, new HashSet<string>(StringComparer.Ordinal),
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["sourceTable"] = sourceTable,
            ["mappingVersion"] = "ddl-2026-08-31",
            ["emailNotification"] = emailNotification != 0 ? "true" : "false"
        })
    {
        EmailNotificationEnabled = emailNotification != 0
    };
}
