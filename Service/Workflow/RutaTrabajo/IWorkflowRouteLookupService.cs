namespace MiApp.Services.Service.Workflow.RutaTrabajo
{
    /// <summary>
    /// Resuelve la ruta efectiva de una tarea Workflow usando el alias de servidor correspondiente.
    /// </summary>
    public interface IWorkflowRouteLookupService
    {
        Task<int?> ResolveByTaskAsync(long idTareaWorkflow, string workflowAlias, string requestId);
    }
}
