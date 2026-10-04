using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public interface ITransitionConnectorResolver
{
    Task<IReadOnlyList<ResolvedTransitionConnector>> ResolveAsync(TransitionResolutionContext context, CancellationToken cancellationToken);
}

public sealed class TransitionConnectorResolver(ITransitionConnectorRepository repository) : ITransitionConnectorResolver
{
    public async Task<IReadOnlyList<ResolvedTransitionConnector>> ResolveAsync(TransitionResolutionContext context, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (context.TaskId <= 0 || context.UserId <= 0 || context.RouteId <= 0 || context.SourceActivityId <= 0) return [];

        List<ResolvedTransitionConnector> connectors;
        if (context.WorkflowId is > 0)
        {
            if (context.SourceFlowActivityId is not > 0)
            {
                return [];
            }

            var flow = await repository.GetFlowConnectorsAsync(context.WorkflowId.Value, context.SourceFlowActivityId.Value, context.UserId, context.WorkflowAlias, cancellationToken);
            connectors = flow.Select(MapFlow).ToList();
        }
        else
        {
            var route = await repository.GetRouteConnectorsAsync(context.RouteId, context.SourceActivityId, context.WorkflowAlias, cancellationToken);
            connectors = route.Select(MapRoute).ToList();
        }

        return connectors
            .GroupBy(static c => (c.Source, c.Id))
            .Select(static g => g.OrderBy(static c => c.Priority).ThenBy(static c => c.DestinationActivityId).First())
            .OrderBy(static c => c.Priority).ThenBy(static c => c.Source).ThenBy(static c => c.Id).ToList();
    }

    private static ResolvedTransitionConnector MapRoute(RouteTransitionConnectorRecord row) => new(
        row.id_actividades_disponibles_envio, checked((int)row.Listado_Actividades_Workflow_Id_Actividad), checked((int)row.Id_Actividad_Siguiente),
        null, null, null, null, checked((int)row.Prioridad_Actividad), ConnectorSource.Ruta, true, BuildRules(
            row.Estado_evia_correo, row.Estado_soicita_autorizacion, row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo, null, "actividades_disponibles_envio"));

    private static ResolvedTransitionConnector MapFlow(FlowTransitionConnectorRecord row) => new(
        row.ID_REGISTRO_ACTIVIDAD_ENVIO, checked((int)row.ID_ACTIVIDAD_FUENTE), row.ID_ACTIVIDAD_DESTINO,
        row.IDENT_ACTIVIDAD_FLUJO_TRAB_FUENTE, row.IDENT_ACTIVIDAD_FLUJO_TRAB_DESTINO, null, null, 0, ConnectorSource.Flujo, true, BuildRules(
            row.Estado_evia_correo, row.Estado_soicita_autorizacion, row.Estado_soicita_autorizacion_firma_digital, row.Estado_copia_estructura,
            row.Estado_asigna_expediente, row.estado_firma_digital, row.estado_valida_balanceo, row.Estado_copia_estructura_total,
            "wf_registro_conectores_actividades_envio_flujo_trabajo"))
        { DestinationWorkflowUserId = row.ID_USUARIO_WORKFLOW_DESTINO };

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
