using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public sealed class InstrumentoArchivisticoCicloService : IInstrumentoArchivisticoCicloService
{
    private readonly IInstrumentoArchivisticoCicloRepository _repository;

    public InstrumentoArchivisticoCicloService(IInstrumentoArchivisticoCicloRepository repository) =>
        _repository = repository;

    public async Task<AppResponses<List<CicloArchivoDto>>> ListCyclesAsync(
        int idInstrumento,
        string alias,
        string requestId)
    {
        if (idInstrumento <= 0)
            return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                InstrumentoArchivisticoErrorCatalog.IdInvalid,
                requestId);

        try
        {
            var instrument = await _repository.GetInstrumentAsync(idInstrumento, alias);
            if (instrument is null)
                return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                    InstrumentoArchivisticoErrorCatalog.NotFound,
                    requestId);

            var rows = await _repository.ListCyclesAsync(instrument.IdTipoInstrumento, alias);
            var typeName = instrument.IdTipoInstrumento switch
            {
                1 => "TRD",
                2 => "TVD",
                _ => "DESCONOCIDO"
            };
            var data = rows.Select(row => new CicloArchivoDto
            {
                IdCiclo = row.IdCiclo,
                NombreCiclo = row.NombreCiclo ?? string.Empty,
                IdInstrumento = instrument.IdInstrumento,
                IdTipoInstrumento = instrument.IdTipoInstrumento,
                TipoInstrumento = typeName
            }).ToList();

            return new AppResponses<List<CicloArchivoDto>>
            {
                success = true,
                message = "OK",
                data = data,
                errors = [],
                meta = new AppMeta { Status = "success", RequestId = requestId, Total = data.Count }
            };
        }
        catch (Exception ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                InstrumentoArchivisticoErrorCatalog.CyclesListFailed,
                requestId,
                ex.Message);
        }
    }
}
