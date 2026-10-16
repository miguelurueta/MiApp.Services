using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
public sealed class InstrumentoArchivisticoQueryService : IInstrumentoArchivisticoQueryService
{
    private readonly IInstrumentoArchivisticoRepository _repository; private readonly IInstrumentoArchivisticoScopePolicy _scopePolicy;
    public InstrumentoArchivisticoQueryService(IInstrumentoArchivisticoRepository repository, IInstrumentoArchivisticoScopePolicy scopePolicy) { _repository = repository; _scopePolicy = scopePolicy; }
    public async Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoDto>>> ListAsync(bool soloActivos, string alias, string requestId)
    {
        try { var scope = await _scopePolicy.ResolveAsync(alias); var rows = await _repository.ListAsync(scope.IdOrganigrama, soloActivos, alias); return Ok<IReadOnlyList<InstrumentoArchivisticoDto>>(rows.Select(x => Map(x, scope.ScopeEfectivo)).ToList(), requestId); }
        catch (UnauthorizedAccessException ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message); }
        catch (Exception ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.ListFailed, requestId, ex.Message); }
    }
    public async Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoDto>>> ListForCreationAsync(int idOrganigrama, int idArea, string alias, string requestId)
    {
        if (idOrganigrama <= 0 || idArea <= 0)
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.IdInvalid, requestId);
        try
        {
            var scope = await _scopePolicy.ResolveAsync(alias);
            if ((!scope.EsGlobal && scope.IdOrganigrama != idOrganigrama)
                || (!scope.EsGlobal && scope.AuthorizedAreaIds?.Contains(idArea) != true))
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId);
            var rows = await _repository.ListForCreationAsync(idOrganigrama, idArea, alias);
            return Ok<IReadOnlyList<InstrumentoArchivisticoDto>>(rows.Select(x => Map(x, scope.ScopeEfectivo)).ToList(), requestId);
        }
        catch (UnauthorizedAccessException ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message); }
        catch (Exception ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoDto>>(InstrumentoArchivisticoErrorCatalog.ListFailed, requestId, ex.Message); }
    }
    public async Task<AppResponses<InstrumentoArchivisticoDetalleDto>> GetByIdAsync(int idInstrumento, string alias, string requestId)
    {
        if (idInstrumento <= 0) return InstrumentoArchivisticoErrorResponseFactory.Build<InstrumentoArchivisticoDetalleDto>(InstrumentoArchivisticoErrorCatalog.IdInvalid, requestId);
        try { var scope = await _scopePolicy.ResolveAsync(alias); var row = await _repository.GetByIdAsync(idInstrumento, alias); if (row is null || (!scope.EsGlobal && row.IdOrganigrama != scope.IdOrganigrama)) return InstrumentoArchivisticoErrorResponseFactory.Build<InstrumentoArchivisticoDetalleDto>(InstrumentoArchivisticoErrorCatalog.NotFound, requestId); var dto = Map(row, scope.ScopeEfectivo); return Ok(new InstrumentoArchivisticoDetalleDto { IdInstrumento = dto.IdInstrumento, NombreInstrumento = dto.NombreInstrumento, IdTipoInstrumento = dto.IdTipoInstrumento, TipoInstrumento = dto.TipoInstrumento, IdOrganigrama = dto.IdOrganigrama, Activo = dto.Activo, ScopeEfectivo = dto.ScopeEfectivo, Descripcion = row.Descripcion }, requestId); }
        catch (UnauthorizedAccessException ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<InstrumentoArchivisticoDetalleDto>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message); }
        catch (Exception ex) { return InstrumentoArchivisticoErrorResponseFactory.Build<InstrumentoArchivisticoDetalleDto>(InstrumentoArchivisticoErrorCatalog.ReadFailed, requestId, ex.Message); }
    }
    public async Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoSerieDto>>> ListSeriesAsync(int idInstrumento, int idArea, string alias, string requestId)
    {
        if (idInstrumento <= 0 || idArea <= 0)
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.IdInvalid, requestId);
        try
        {
            var scope = await _scopePolicy.ResolveAsync(alias);
            var instrument = await _repository.GetByIdAsync(idInstrumento, alias);
            if (instrument is null || (!scope.EsGlobal && instrument.IdOrganigrama != scope.IdOrganigrama))
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.NotFound, requestId);
            if (!scope.EsGlobal && scope.AuthorizedAreaIds?.Contains(idArea) != true)
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId);
            if (instrument.IdOrganigrama is not > 0)
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.NotFound, requestId);
            var selectable = await _repository.ListForCreationAsync(instrument.IdOrganigrama.Value, idArea, alias);
            if (!selectable.Any(x => x.IdInstrumento == idInstrumento))
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.NotFound, requestId);
            var rows = await _repository.ListSeriesAsync(idInstrumento, idArea, scope.EsGlobal ? null : scope.AuthorizedAreaIds, alias);
            var data = rows.Select(x => new InstrumentoArchivisticoSerieDto
            {
                IdSerie = x.IdSerie,
                CodigoSerie = x.ConsecutivoSerie.ToString(System.Globalization.CultureInfo.InvariantCulture),
                NombreSerie = x.NombreSerie ?? string.Empty,
                IdInstrumento = x.IdInstrumento,
                IdArea = x.IdArea,
                Seleccionable = x.EstadoPublicoSerie == 1
            }).ToList();
            return Ok<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(data, requestId);
        }
        catch (UnauthorizedAccessException ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message);
        }
        catch (Exception ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSerieDto>>(InstrumentoArchivisticoErrorCatalog.SeriesListFailed, requestId, ex.Message);
        }
    }
    public async Task<AppResponses<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>> ListSubSeriesAsync(
        int idInstrumento, int idSerie, string alias, string requestId)
    {
        if (idInstrumento <= 0)
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.IdInvalid, requestId);
        if (idSerie <= 0)
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.SeriesIdInvalid, requestId);
        try
        {
            var scope = await _scopePolicy.ResolveAsync(alias);
            var instrument = await _repository.GetByIdAsync(idInstrumento, alias);
            if (instrument is null || (!scope.EsGlobal && instrument.IdOrganigrama != scope.IdOrganigrama))
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.NotFound, requestId);
            var series = await _repository.GetSeriesAsync(idInstrumento, idSerie, scope.EsGlobal ? null : scope.AuthorizedAreaIds, alias);
            if (series is null)
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.SeriesNotFound, requestId);
            if (instrument.IdOrganigrama is not > 0 || series.IdArea is not > 0)
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.SeriesNotFound, requestId);
            var selectable = await _repository.ListForCreationAsync(instrument.IdOrganigrama.Value, series.IdArea.Value, alias);
            if (!selectable.Any(x => x.IdInstrumento == idInstrumento))
                return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.SeriesNotFound, requestId);
            var rows = await _repository.ListSubSeriesAsync(idInstrumento, idSerie, alias);
            var data = rows.Select(x => new InstrumentoArchivisticoSubSerieDto
            {
                IdSubSerie = x.IdSubSerie,
                CodigoSubSerie = string.IsNullOrWhiteSpace(x.CodigoArbitrario)
                    ? x.ConsecutivoSubSerie.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : x.CodigoArbitrario.Trim(),
                NombreSubSerie = x.NombreSubSerie ?? string.Empty,
                IdSerie = x.IdSerie,
                IdInstrumento = x.IdInstrumento,
                Seleccionable = x.EstadoSubSerie == 1 && x.EstadoPublicoSubSerie == 1
            }).ToList();
            return Ok<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(data, requestId);
        }
        catch (UnauthorizedAccessException ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message);
        }
        catch (Exception ex)
        {
            return InstrumentoArchivisticoErrorResponseFactory.Build<IReadOnlyList<InstrumentoArchivisticoSubSerieDto>>(InstrumentoArchivisticoErrorCatalog.SubSeriesListFailed, requestId, ex.Message);
        }
    }
    private static InstrumentoArchivisticoDto Map(InstrumentoArchivisticoRow row, string scope) => new() { IdInstrumento = row.IdInstrumento, NombreInstrumento = row.NombreInstrumento ?? string.Empty, IdTipoInstrumento = row.IdTipoInstrumento, TipoInstrumento = row.IdTipoInstrumento switch { 1 => "TRD", 2 => "TVD", _ => "DESCONOCIDO" }, IdOrganigrama = row.IdOrganigrama, Activo = row.EstadoInstrumento == 1, ScopeEfectivo = scope };
    private static AppResponses<T> Ok<T>(T data, string id) => new()
    {
        success = true,
        message = "OK",
        data = data,
        errors = [],
        meta = new AppMeta
        {
            Status = "success",
            RequestId = id,
            Total = data is System.Collections.ICollection collection ? collection.Count : 0
        }
    };
}
