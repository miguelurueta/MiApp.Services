using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction
{
    public interface IStorageTransactionCoordinator
    {
        Task<StorageTransactionResult> ExecuteAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation);
    }
}
