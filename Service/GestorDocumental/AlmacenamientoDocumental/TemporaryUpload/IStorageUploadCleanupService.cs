using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public interface IStorageUploadCleanupService
    {
        Task<int> CleanupExpiredAsync();
    }
}
