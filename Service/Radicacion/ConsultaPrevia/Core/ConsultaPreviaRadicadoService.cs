using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Core
{
    public sealed class ConsultaPreviaRadicadoService : IConsultaPreviaRadicadoService
    {
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;

        public ConsultaPreviaRadicadoService(IConsultaPreviaRadicadoEstructuraService estructuraService)
        {
            _estructuraService = estructuraService;
        }

        public Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> GetEstructuraAsync(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            return _estructuraService.GetEstructuraAsync(
                idPlantilla,
                tipo,
                defaultDbAlias,
                usuarioId,
                requestId,
                cancellationToken);
        }
    }
}
