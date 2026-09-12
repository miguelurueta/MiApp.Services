using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public interface IInstrumentoArchivisticoCicloService
{
    Task<AppResponses<List<CicloArchivoDto>>> ListCyclesAsync(int idInstrumento, string alias, string requestId);
}
