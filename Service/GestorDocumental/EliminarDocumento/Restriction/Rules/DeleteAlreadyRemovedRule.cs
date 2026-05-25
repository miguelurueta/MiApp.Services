using System;
using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteAlreadyRemovedRule : IStorageDeleteRestriction
    {
        public int Order => 20;
        public string Code => "DELETE_ALREADY_REMOVED";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            var wasMarkedAsDeleted = !string.IsNullOrWhiteSpace(context.Snapshot.LastOperation)
                && context.Snapshot.LastOperation.Contains("ELIM", StringComparison.OrdinalIgnoreCase);

            if (wasMarkedAsDeleted)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "El documento ya fue marcado como eliminado previamente",
                    Order,
                    "idAlmacen",
                    nameof(DeleteAlreadyRemovedRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
