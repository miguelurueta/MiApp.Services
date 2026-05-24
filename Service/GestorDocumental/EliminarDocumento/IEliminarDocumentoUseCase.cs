using System.Threading.Tasks;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento
{
    public interface IEliminarDocumentoUseCase
    {
        Task<AppResponses<StorageDeleteResult?>> ExecuteAsync(StorageDeleteRequest request);
    }
}
