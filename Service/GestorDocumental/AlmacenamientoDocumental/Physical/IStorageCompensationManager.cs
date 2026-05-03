using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStorageCompensationManager
    {
        Task ExecuteAsync(StorageCompensationPlan compensationPlan, string requestId);
    }
}
