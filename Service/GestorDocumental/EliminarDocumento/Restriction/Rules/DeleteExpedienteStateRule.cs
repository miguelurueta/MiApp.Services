using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteExpedienteStateRule : IStorageDeleteRestriction
    {
        public int Order => 50;
        public string Code => "DELETE_EXPEDIENTE_BLOCKED";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            if (context.Snapshot.IsExpedienteClosed)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "Documento asociado a expediente cerrado o inactivo. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteExpedienteStateRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
