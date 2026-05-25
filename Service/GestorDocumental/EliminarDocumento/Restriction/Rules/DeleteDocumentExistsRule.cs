using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteDocumentExistsRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteDocumentExistsRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 10;
        public string Code => "DELETE_NOT_FOUND";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            context.Snapshot ??= await _dataProvider.ResolveSnapshotAsync(context, cancellationToken);
            if (context.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No existe documento para el idAlmacen indicado",
                    Order,
                    "idAlmacen",
                    nameof(DeleteDocumentExistsRule));
            }

            return StorageDeleteRuleResultFactory.Allow();
        }
    }
}
