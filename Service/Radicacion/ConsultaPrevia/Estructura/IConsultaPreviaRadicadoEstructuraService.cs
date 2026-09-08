using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura
{
    public interface IConsultaPreviaRadicadoEstructuraService
    {
        Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> GetEstructuraAsync(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);
    }
}
