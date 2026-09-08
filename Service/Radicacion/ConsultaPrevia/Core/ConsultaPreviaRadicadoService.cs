using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Acciones;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Detalle;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Query;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Core
{
    public sealed class ConsultaPreviaRadicadoService : IConsultaPreviaRadicadoService
    {
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoQueryService? _queryService;
        private readonly IConsultaPreviaRadicadoDetalleService? _detalleService;
        private readonly IConsultaPreviaRadicadoActionService? _actionService;

        public ConsultaPreviaRadicadoService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoQueryService? queryService = null,
            IConsultaPreviaRadicadoDetalleService? detalleService = null,
            IConsultaPreviaRadicadoActionService? actionService = null)
        {
            _estructuraService = estructuraService;
            _queryService = queryService;
            _detalleService = detalleService;
            _actionService = actionService;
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

        public Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> GetDetalleAsync(
            string radicado,
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            if (_detalleService == null)
            {
                return Task.FromResult(new AppResponses<ConsultaPreviaRadicadoDetalleDto>
                {
                    success = false,
                    message = "Servicio de detalle de consulta previa no configurado.",
                    data = null!,
                    errors = []
                });
            }

            return _detalleService.GetDetalleAsync(
                radicado,
                idPlantilla,
                tipo,
                defaultDbAlias,
                usuarioId,
                requestId,
                cancellationToken);
        }

        public Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> CopiarDatosAsync(
            ConsultaPreviaRadicadoCopiarDatosRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            if (_actionService == null)
            {
                return Task.FromResult(new AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>
                {
                    success = false,
                    message = "Servicio de acciones de consulta previa no configurado.",
                    data = null!,
                    errors = []
                });
            }

            return _actionService.CopiarDatosAsync(
                request,
                defaultDbAlias,
                usuarioId,
                requestId,
                cancellationToken);
        }

        public Task<AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>> AnexarExpedienteAsync(
            ConsultaPreviaRadicadoAnexarExpedienteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken)
        {
            if (_actionService == null)
            {
                return Task.FromResult(new AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>
                {
                    success = false,
                    message = "Servicio de acciones de consulta previa no configurado.",
                    data = null!,
                    errors = []
                });
            }

            return _actionService.AnexarExpedienteAsync(
                request,
                defaultDbAlias,
                usuarioId,
                permisos,
                requestId,
                cancellationToken);
        }

        public Task<AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>> RelacionarAsync(
            ConsultaPreviaRadicadoRelacionRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken)
        {
            if (_actionService == null)
            {
                return Task.FromResult(new AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>
                {
                    success = false,
                    message = "Servicio de acciones de consulta previa no configurado.",
                    data = null!,
                    errors = []
                });
            }

            return _actionService.RelacionarAsync(
                request,
                defaultDbAlias,
                usuarioId,
                permisos,
                requestId,
                cancellationToken);
        }
    }
}
