using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStoragePhysicalPhaseExecutor
    {
        Task<StoragePhysicalStatusModel> ExecuteAsync(StorageContext context, StorageTransactionResult transactionResult);
    }
}
