using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Core
{
    public interface IConsultaPreviaRadicadoService
    {
        Task<AppResponses<ConsultaPreviaRadicadoEstructuraDto>> GetEstructuraAsync(
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<DynamicUiTableDto>> QueryAsync(
            ConsultaPreviaRadicadoQueryRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>> GetAutocompleteAsync(
            long idPlantilla,
            string nombreCanonico,
            ConsultaPreviaRadicadoAutocompleteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoDetalleDto>> GetDetalleAsync(
            string radicado,
            long idPlantilla,
            string tipo,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> CopiarDatosAsync(
            ConsultaPreviaRadicadoCopiarDatosRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>> AnexarExpedienteAsync(
            ConsultaPreviaRadicadoAnexarExpedienteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>> RelacionarAsync(
            ConsultaPreviaRadicadoRelacionRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken);
    }
}
