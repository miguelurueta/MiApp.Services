using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Query;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Core
{
    public sealed class ConsultaPreviaRadicadoService : IConsultaPreviaRadicadoService
    {
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoQueryService? _queryService;

        public ConsultaPreviaRadicadoService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoQueryService? queryService = null)
        {
            _estructuraService = estructuraService;
            _queryService = queryService;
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

        public Task<AppResponses<DynamicUiTableDto>> QueryAsync(
            ConsultaPreviaRadicadoQueryRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            if (_queryService == null)
            {
                return Task.FromResult(new AppResponses<DynamicUiTableDto>
                {
                    success = false,
                    message = "Servicio de consulta previa no configurado.",
                    data = null!,
                    errors = []
                });
            }

            return _queryService.QueryAsync(
                request,
                defaultDbAlias,
                usuarioId,
                requestId,
                cancellationToken);
        }
    }
}
