using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public interface IStoragePlanBuilder
    {
        StorageFilePlanModel BuildFilePlan(StorageContext context, StorageTransactionResult transactionResult);
    }
}