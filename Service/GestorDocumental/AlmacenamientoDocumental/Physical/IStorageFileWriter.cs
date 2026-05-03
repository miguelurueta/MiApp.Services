using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStorageFileWriter
    {
        Task<string> CopyAsync(StorageFilePlanModel plan, StorageCompensationPlan compensationPlan, string requestId);
    }
}
