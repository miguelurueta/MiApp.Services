using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteWorkflowStateRule : IStorageDeleteRestriction
    {
        public int Order => 40;
        public string Code => "DELETE_WORKFLOW_BLOCKED";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            if (context.Snapshot.IdTareaWorkflow > 0)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "Documento vinculado a workflow activo. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteWorkflowStateRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
