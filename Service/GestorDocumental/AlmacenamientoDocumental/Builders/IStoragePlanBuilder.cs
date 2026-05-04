using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public interface IStoragePlanBuilder
    {
        Task<StorageFilePlanModel> BuildFilePlanAsync(StorageContext context, StorageTransactionResult transactionResult);
    }
}
