using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public sealed class InstrumentoArchivisticoCicloService : IInstrumentoArchivisticoCicloService
{
    private readonly IInstrumentoArchivisticoCicloRepository _repository;
    private readonly IInstrumentoArchivisticoRepository _instrumentRepository;
    private readonly IInstrumentoArchivisticoScopePolicy _scopePolicy;

    public InstrumentoArchivisticoCicloService(
        IInstrumentoArchivisticoCicloRepository repository,
        IInstrumentoArchivisticoRepository instrumentRepository,
        IInstrumentoArchivisticoScopePolicy scopePolicy)
    {
        _repository = repository;
        _instrumentRepository = instrumentRepository;
        _scopePolicy = scopePolicy;
    }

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
            var scope = await _scopePolicy.ResolveAsync(alias);
            var visibleInstrument = await _instrumentRepository.GetByIdAsync(idInstrumento, alias);
            if (visibleInstrument is null || (!scope.EsGlobal && visibleInstrument.IdOrganigrama != scope.IdOrganigrama))
                return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                    InstrumentoArchivisticoErrorCatalog.NotFound,
                    requestId);
            var visibleSeries = await _instrumentRepository.ListSeriesAsync(idInstrumento,
                scope.EsGlobal ? null : scope.AuthorizedAreaIds, alias);
            if (visibleSeries.Count == 0)
                return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                    InstrumentoArchivisticoErrorCatalog.NotFound,
                    requestId);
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
        catch (UnauthorizedAccessException ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<List<CicloArchivoDto>>(
                InstrumentoArchivisticoErrorCatalog.ScopeUnresolved,
                requestId,
                ex.Message);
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
