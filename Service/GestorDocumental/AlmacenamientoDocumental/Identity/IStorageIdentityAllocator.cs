using System.Data;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public interface IStorageIdentityAllocator
    {
        Task<StorageIdentityReservationResult> ReserveAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction);
    }
}
