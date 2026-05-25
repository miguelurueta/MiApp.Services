using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSnapshotConsistencyRule : IStorageDeleteRestriction
    {
        public int Order => 60;
        public string Code => "DELETE_SNAPSHOT_INCONSISTENT";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            if (string.IsNullOrWhiteSpace(context.Snapshot.NombreGabinete)
                || context.Snapshot.Disco <= 0
                || context.Snapshot.Carpeta <= 0
                || context.Snapshot.Paginas <= 0)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "Snapshot inconsistente para eliminación documental",
                    Order,
                    "snapshot",
                    nameof(DeleteSnapshotConsistencyRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
