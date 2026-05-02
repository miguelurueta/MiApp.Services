using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public interface IStorageIdentityPolicy
    {
        StorageIdentityReservationResult Calculate(SystemStorageRow current, int numeroPaginasDocumento);
    }
}
