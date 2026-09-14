using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public interface IInstrumentoArchivisticoRetencionService
{
    Task<AppResponses<InstrumentoArchivisticoRetencionDto>> CalculateAsync(
        int idInstrumento,
        int idSerie,
        int? idSubSerie,
        string fechaBase,
        string alias,
        int usuarioId,
        string requestId);
}
