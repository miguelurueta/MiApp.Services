using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteWorkflowStateRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteWorkflowStateRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 40;
        public string Code => "DELETE_WORKFLOW_BLOCKED";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var workflowState = context.Snapshot.WorkflowRelationState;
            if (workflowState == null || !workflowState.HasWorkflowTaskHint)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            if (workflowState.IsRuntimeInvalid)
            {
                return StorageDeleteRuleResultFactory.Block(
                    "DELETE_RUNTIME_INVALID",
                    workflowState.RuntimeInvalidMessage ?? "Relación workflow inválida para eliminación.",
                    Order,
                    "workflow",
                    nameof(DeleteWorkflowStateRule));
            }

            if (!workflowState.HasRelationRow)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            DeleteSourceModuleCatalog.TryNormalize(context.SourceModule, out var sourceModule);
            if (!string.Equals(sourceModule, DeleteSourceModuleCatalog.Workflow, StringComparison.OrdinalIgnoreCase))
            {
                var nombreGabinete = string.IsNullOrWhiteSpace(context.Snapshot.NombreGabinete)
                    ? context.NombreGabinete?.Trim() ?? string.Empty
                    : context.Snapshot.NombreGabinete.Trim();

                var hasMasterDelete = !string.IsNullOrWhiteSpace(nombreGabinete) &&
                    await _dataProvider.HasMasterDeleteByGabineteAsync(
                        context.UsuarioId,
                        nombreGabinete,
                        context.DefaultDbAlias,
                        cancellationToken);

                if (!hasMasterDelete)
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "Documento relacionado a workflow debe eliminarse desde módulo WORKFLOW.",
                        Order,
                        "sourceModule",
                        nameof(DeleteWorkflowStateRule));
                }
            }

            if (!workflowState.IsPrincipalDocument)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            if (!workflowState.HasReplacementCandidate)
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "Documento principal workflow sin documento sustituto. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteWorkflowStateRule));
            }

            return StorageDeleteRuleResultFactory.Allow();
        }
    }
}
