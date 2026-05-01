using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders
{
    public interface IStorageXmlBuilder
    {
        StorageXmlModel BuildXmlModel(StorageContext context, StorageTransactionResult transactionResult);
    }
}