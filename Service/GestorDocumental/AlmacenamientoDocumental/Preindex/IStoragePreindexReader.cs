using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public interface IStoragePreindexReader
    {
        Task<StoragePreindexResult> ReadAsync(StoragePreindexFile file);
    }
}
