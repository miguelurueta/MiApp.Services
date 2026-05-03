using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public interface IWorkflowStorageLogBuilder
    {
        WorkflowStorageLogModel Build(
            StorageContext context,
            StorageTransactionResult transactionResult);
    }
}
