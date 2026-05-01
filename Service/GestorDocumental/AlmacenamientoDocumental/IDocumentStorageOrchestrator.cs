using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public interface IDocumentStorageOrchestrator
    {
        Task<AlmacenarDocumentoResult> ExecuteAsync(StorageContext context);
    }
}