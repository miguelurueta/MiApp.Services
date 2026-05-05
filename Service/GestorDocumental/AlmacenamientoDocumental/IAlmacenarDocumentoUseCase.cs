using System.Threading.Tasks;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public interface IAlmacenarDocumentoUseCase
    {
        Task<AppResponses<AlmacenarDocumentoResponse?>> ExecuteAsync(
            AlmacenarDocumentoRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null);
    }
}
