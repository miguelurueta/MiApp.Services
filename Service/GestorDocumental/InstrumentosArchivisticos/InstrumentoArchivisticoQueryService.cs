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
        try { var scope = _scopePolicy.Resolve(); var rows = await _repository.ListAsync(scope.IdOrganigrama, soloActivos, alias); return Ok<IReadOnlyList<InstrumentoArchivisticoDto>>(rows.Select(x => Map(x, scope.ScopeEfectivo)).ToList(), requestId); }
        catch (UnauthorizedAccessException) { return Fail<IReadOnlyList<InstrumentoArchivisticoDto>>("INSTRUMENTO_SCOPE_UNRESOLVED", "No fue posible resolver el alcance del usuario.", requestId); }
        catch { return Fail<IReadOnlyList<InstrumentoArchivisticoDto>>("INSTRUMENTO_LIST_FAILED", "No fue posible consultar los instrumentos archivísticos.", requestId); }
    }
    public async Task<AppResponses<InstrumentoArchivisticoDetalleDto>> GetByIdAsync(int idInstrumento, string alias, string requestId)
    {
        if (idInstrumento <= 0) return Fail<InstrumentoArchivisticoDetalleDto>("INSTRUMENTO_ID_INVALID", "El identificador del instrumento no es válido.", requestId);
        try { var scope = _scopePolicy.Resolve(); var row = await _repository.GetByIdAsync(idInstrumento, alias); if (row is null || (!scope.EsGlobal && row.IdOrganigrama != scope.IdOrganigrama)) return Fail<InstrumentoArchivisticoDetalleDto>("INSTRUMENTO_NOT_FOUND", "El instrumento no existe.", requestId); var dto = Map(row, scope.ScopeEfectivo); return Ok(new InstrumentoArchivisticoDetalleDto { IdInstrumento = dto.IdInstrumento, NombreInstrumento = dto.NombreInstrumento, IdTipoInstrumento = dto.IdTipoInstrumento, TipoInstrumento = dto.TipoInstrumento, IdOrganigrama = dto.IdOrganigrama, Activo = dto.Activo, ScopeEfectivo = dto.ScopeEfectivo, Descripcion = row.Descripcion }, requestId); }
        catch (UnauthorizedAccessException) { return Fail<InstrumentoArchivisticoDetalleDto>("INSTRUMENTO_SCOPE_UNRESOLVED", "No fue posible resolver el alcance del usuario.", requestId); }
        catch { return Fail<InstrumentoArchivisticoDetalleDto>("INSTRUMENTO_READ_FAILED", "No fue posible consultar el instrumento archivístico.", requestId); }
    }
    private static InstrumentoArchivisticoDto Map(InstrumentoArchivisticoRow row, string scope) => new() { IdInstrumento = row.IdInstrumento, NombreInstrumento = row.NombreInstrumento ?? string.Empty, IdTipoInstrumento = row.IdTipoInstrumento, TipoInstrumento = row.IdTipoInstrumento switch { 1 => "TRD", 2 => "TVD", _ => "DESCONOCIDO" }, IdOrganigrama = row.IdOrganigrama, Activo = row.EstadoInstrumento == 1, ScopeEfectivo = scope };
    private static AppResponses<T> Ok<T>(T data, string id) => new() { success = true, message = "OK", data = data, errors = [], meta = new AppMeta { Status = "success", RequestId = id } };
    private static AppResponses<T> Fail<T>(string code, string message, string id) => new() { success = false, message = code, errors = [new { Code = code, UserMessage = message, RequestId = id }], meta = new AppMeta { Status = "error", RequestId = id } };
}
