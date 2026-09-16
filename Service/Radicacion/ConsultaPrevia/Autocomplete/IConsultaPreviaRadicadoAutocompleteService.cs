using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Autocomplete
{
    public interface IConsultaPreviaRadicadoAutocompleteProvider
    {
        string Strategy { get; }

        Task<ConsultaPreviaRadicadoAutocompleteResult> GetValuesAsync(
            ConsultaPreviaRadicadoAutocompleteQuery query,
            string defaultDbAlias,
            string requestId,
            CancellationToken cancellationToken);
    }

    public interface IConsultaPreviaRadicadoAutocompleteService
    {
        Task<AppResponses<ConsultaPreviaRadicadoAutocompleteResponseDto>> GetAutocompleteAsync(
            long idPlantilla,
            string nombreCanonico,
            ConsultaPreviaRadicadoAutocompleteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);
    }
}
