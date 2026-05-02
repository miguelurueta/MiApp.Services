using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public interface IStorageDiskQuotaPolicy
    {
        void ValidateDiskAvailable(DiskQuotaStatusModel? status);
    }

    public sealed class StorageDiskQuotaPolicy : IStorageDiskQuotaPolicy
    {
        public void ValidateDiskAvailable(DiskQuotaStatusModel? status)
        {
            if (status == null)
            {
                throw new StorageTransactionException("Disco no configurado en disco_detalle");
            }

            if (string.Equals(status.EstadoDisco, "SL", StringComparison.OrdinalIgnoreCase))
            {
                throw new StorageTransactionException($"Disco {status.Disco} sobrepaso el limite de capacidad");
            }
        }
    }
}
