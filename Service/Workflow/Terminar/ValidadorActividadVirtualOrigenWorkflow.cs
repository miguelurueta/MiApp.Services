using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.Workflow.Terminar;

/// <summary>Acredita una actividad operativa distinta de la configurada en un nodo virtual del flujo.</summary>
public interface IValidadorActividadVirtualOrigenWorkflow
{
    /// <summary>Contrasta el responsable persistido, su grupo y actividad con el estado y actor autorizados.</summary>
    /// <param name="tarea">Estado seleccionado y propietario previamente autorizados.</param>
    /// <param name="nodo">Nodo único leído del flujo persistido.</param>
    /// <param name="identidad">Identidad Workflow resuelta desde la sesión autenticada.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas de configuración y relaciones.</param>
    /// <returns>Verdadero solo para un destino virtual cuya resolución coincide con el estado y actor.</returns>
    Task<bool> ValidarOrigenVirtualAsync(WorkflowPreviewTaskRow tarea, WorkflowFlowActivityRow nodo,
        WorkflowPreviewIdentity identidad, CancellationToken cancellationToken);
}

/// <summary>Reutiliza las políticas y relaciones backend de los dos destinos virtuales compatibles con el legado.</summary>
/// <param name="politicas">Clasifica la actividad configurada sin inferir su tipo por el nombre visible.</param>
/// <param name="destinosVirtuales">Resuelve responsable, grupo y actividad con cardinalidad única.</param>
/// <param name="usuarioActual">Aporta exclusivamente el alias DA autorizado de la sesión.</param>
public sealed class ValidadorActividadVirtualOrigenWorkflow(
    IWorkflowActivityDestinationPolicyResolver politicas,
    IWorkflowVirtualDestinationRepository destinosVirtuales,
    ICurrentUserService usuarioActual) : IValidadorActividadVirtualOrigenWorkflow
{
    /// <summary>Admite la diferencia de actividad únicamente cuando las relaciones persistidas la justifican.</summary>
    /// <param name="tarea">Estado seleccionado con actividad operativa y propietario efectivos.</param>
    /// <param name="nodo">Nodo único que conserva la posición dentro del flujo.</param>
    /// <param name="identidad">Actor autorizado con ruta y grupo actuales.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas existentes.</param>
    /// <returns>Resultado de la acreditación; una relación ausente o incoherente devuelve falso.</returns>
    /// <exception cref="OperationCanceledException">La operación fue cancelada.</exception>
    /// <remarks>Los fallos de persistencia se propagan al resolvedor canónico y conservan su diagnóstico tipado.</remarks>
    public async Task<bool> ValidarOrigenVirtualAsync(WorkflowPreviewTaskRow tarea, WorkflowFlowActivityRow nodo,
        WorkflowPreviewIdentity identidad, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (tarea.FlowId is not > 0 || nodo.FlowId != tarea.FlowId
            || nodo.FlowActivityId != tarea.FlowActivityId || nodo.ActivityId is not > 0
            || tarea.RouteId != identidad.WorkflowRouteId || tarea.WorkflowUserId != identidad.WorkflowUserId
            || (tarea.FlowWorkflowUserId > 0 && tarea.FlowWorkflowUserId != identidad.WorkflowUserId))
            return false;

        var politica = await politicas.ResolveAsync(nodo.ActivityId.Value, identidad.WorkflowAlias, cancellationToken)
            .ConfigureAwait(false);
        var tipo = politica?.DestinationPolicy switch
        {
            WorkflowNormalDestinationPolicy.ResponsibleUser => WorkflowVirtualDestinationKind.ResponsibleUser,
            WorkflowNormalDestinationPolicy.FilingResponsibleUser => WorkflowVirtualDestinationKind.FilingResponsibleUser,
            _ => (WorkflowVirtualDestinationKind?)null
        };
        var aliasRadicacion = usuarioActual.GetClaimValue("defaulalias")?.Trim();
        if (tipo is null || string.IsNullOrWhiteSpace(aliasRadicacion)) return false;

        var destino = await destinosVirtuales.ResolveAsync(tipo.Value, tarea.TaskId, tarea.RouteId,
            identidad.WorkflowAlias, aliasRadicacion, cancellationToken).ConfigureAwait(false);
        return destino.IsReady && destino.WorkflowUserId == identidad.WorkflowUserId
            && destino.WorkflowGroupId == identidad.WorkflowGroupId
            && destino.ActivityId == tarea.ActivityId;
    }
}
