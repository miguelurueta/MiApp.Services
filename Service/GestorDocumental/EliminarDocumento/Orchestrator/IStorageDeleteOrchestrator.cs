using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Orchestrator
{
    public interface IStorageDeleteOrchestrator
    {
        Task<StorageDeleteTransactionResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default);
    }
}
