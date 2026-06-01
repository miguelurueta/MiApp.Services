using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public interface IStorageIdentityReservationCoordinator
    {
        Task<StorageIdentityReservationResult> ReserveAsync(StorageContext context);
    }
}
