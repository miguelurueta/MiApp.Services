using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Transaction
{
    public interface IStorageDeleteTransactionCoordinator
    {
        Task<StorageDeleteTransactionResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default);
    }
}
