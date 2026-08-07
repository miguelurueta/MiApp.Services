using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;

namespace MiApp.Services.Service.Workflow.RutaTrabajo
{
    public sealed class WorkflowRouteLookupService : IWorkflowRouteLookupService
    {
        private readonly IWorkflowRouteLookupRepository _repository;
        public WorkflowRouteLookupService(IWorkflowRouteLookupRepository repository) => _repository = repository;

        public Task<int?> ResolveByTaskAsync(long idTareaWorkflow, string workflowAlias, string requestId) =>
            _repository.ResolveByTaskAsync(idTareaWorkflow, workflowAlias);
    }
}
