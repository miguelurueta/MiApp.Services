using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStorageXmlWriter
    {
        Task<string> WriteAsync(StorageFilePlanModel plan, StorageXmlModel xmlModel, StorageCompensationPlan compensationPlan, string requestId);
    }
}
