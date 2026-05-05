using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStoragePhysicalPathService
    {
        Task<StoragePhysicalPathModel> ResolveAsync(StorageContext context, StorageIdentityModel identity);
    }
}
