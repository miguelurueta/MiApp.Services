using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteRadicadoInventarioRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteRadicadoInventarioRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 45;
        public string Code => "DELETE_RADICADO_INVENTORY_BLOCKED";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            if (!DeleteSourceModuleCatalog.TryNormalize(context.SourceModule, out var sourceModule)
                || sourceModule != DeleteSourceModuleCatalog.GdProduccion)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            // Workflow activo se bloquea en su regla dedicada para evitar duplicidad de causal.
            if (context.Snapshot.IdTareaWorkflow > 0)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var hasMasterDelete = await _dataProvider.HasMasterDeleteByGabineteAsync(
                context.UsuarioId,
                context.Snapshot.NombreGabinete,
                context.DefaultDbAlias,
                cancellationToken);

            if (hasMasterDelete)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var idInventario = await _dataProvider.GetInventarioIdByDocumentAsync(
                context.Snapshot.NombreGabinete,
                context.IdAlmacen,
                context.DefaultDbAlias,
                cancellationToken);

            if (!idInventario.HasValue || idInventario.Value <= 0)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            var radicado = await _dataProvider.GetRadicadoByInventarioIdAsync(
                idInventario.Value,
                context.DefaultDbAlias,
                cancellationToken);

            if (string.IsNullOrWhiteSpace(radicado))
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            return StorageDeleteRuleResultFactory.Block(
                Code,
                "Documento relacionado a inventario con radicado. Eliminación bloqueada.",
                Order,
                "idAlmacen",
                nameof(DeleteRadicadoInventarioRule));
        }
    }
}
