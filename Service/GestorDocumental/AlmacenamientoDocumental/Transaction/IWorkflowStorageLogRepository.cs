using System.Data;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction
{
    public interface IWorkflowStorageLogRepository
    {
        Task InsertAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction);
    }
}
