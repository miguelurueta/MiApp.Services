using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public interface IStorageUploadSessionStore
    {
        Task CreateAsync(StorageTemporaryUploadMetadata metadata);
        Task<StorageTemporaryUploadMetadata?> GetAsync(string rutaTemporalId, string archivoTemporalId);
        Task SaveAsync(StorageTemporaryUploadMetadata metadata);
        Task DeleteAsync(string rutaTemporalId);
    }
}
