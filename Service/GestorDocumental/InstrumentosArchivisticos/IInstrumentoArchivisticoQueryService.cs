using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
public interface IInstrumentoArchivisticoQueryService
{
    Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoDto>>> ListAsync(bool soloActivos, string alias, string requestId);
    Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoDto>>> ListForCreationAsync(int idOrganigrama, int idArea, string alias, string requestId);
    Task<AppResponses<InstrumentoArchivisticoDetalleDto>> GetByIdAsync(int idInstrumento, string alias, string requestId);
    Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoSerieDto>>> ListSeriesAsync(int idInstrumento, int idArea, string alias, string requestId);
    Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>> ListSubSeriesAsync(int idInstrumento, int idSerie, string alias, string requestId);
}
