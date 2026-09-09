using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public interface IExpedienteService
{
    Task<AppResponses<PagedResultDto<ExpedienteSearchResultDto>>> SearchAsync(ExpedienteSearchRequestDto request, string alias, string requestId);
    Task<AppResponses<ExpedienteDetalleDto>> GetByIdAsync(int id, string alias, string requestId);
    Task<AppResponses<ValidarSeleccionExpedienteResponseDto>> ValidateAsync(int id, ValidarSeleccionExpedienteRequestDto request, string alias, string requestId);
    AppResponses<ExpedienteCapabilitiesDto> Capabilities(string requestId);
}

public sealed class ExpedienteService : IExpedienteService
{
    private static readonly HashSet<string> Modules = new(StringComparer.OrdinalIgnoreCase) { "RADICACION", "PRODUCCION", "WORKFLOW", "ALMACENAMIENTO", "MIGRACION" };
    private readonly IExpedienteRepository _repository;
    public ExpedienteService(IExpedienteRepository repository) => _repository = repository;

    public async Task<AppResponses<PagedResultDto<ExpedienteSearchResultDto>>> SearchAsync(ExpedienteSearchRequestDto request, string alias, string requestId)
    {
        var limit = Math.Clamp(request.Limit, 1, 50); var offset = Math.Max(0, request.Offset);
        if (string.IsNullOrWhiteSpace(request.Texto)) return Fail<PagedResultDto<ExpedienteSearchResultDto>>("EXPEDIENTE_SEARCH_TEXT_REQUIRED", "El texto de busqueda es requerido.", requestId);
        try { var rows = await _repository.SearchAsync(request.Texto, limit, offset, request.SoloActivos, request.IncluirCerrados, alias); return Ok(new PagedResultDto<ExpedienteSearchResultDto> { Items = rows, Total = rows.Count, Limit = limit, Offset = offset }, requestId); }
        catch { return Fail<PagedResultDto<ExpedienteSearchResultDto>>("EXPEDIENTE_SEARCH_FAILED", "No fue posible consultar los expedientes.", requestId); }
    }

    public async Task<AppResponses<ExpedienteDetalleDto>> GetByIdAsync(int id, string alias, string requestId)
    {
        if (id <= 0) return Fail<ExpedienteDetalleDto>("EXPEDIENTE_ID_INVALID", "El identificador de expediente no es valido.", requestId);
        try { var row = await _repository.GetByIdAsync(id, alias); return row is null ? Fail<ExpedienteDetalleDto>("EXPEDIENTE_NOT_FOUND", "El expediente no existe.", requestId) : Ok(row, requestId); }
        catch { return Fail<ExpedienteDetalleDto>("EXPEDIENTE_READ_FAILED", "No fue posible consultar el expediente.", requestId); }
    }

    public async Task<AppResponses<ValidarSeleccionExpedienteResponseDto>> ValidateAsync(int id, ValidarSeleccionExpedienteRequestDto request, string alias, string requestId)
    {
        if (!Modules.Contains(request.ModuloOrigen?.Trim() ?? "")) return Fail<ValidarSeleccionExpedienteResponseDto>("EXPEDIENTE_MODULE_INVALID", "El modulo de origen no esta permitido.", requestId);
        var detail = await GetByIdAsync(id, alias, requestId);
        if (!detail.success) return Fail<ValidarSeleccionExpedienteResponseDto>("EXPEDIENTE_NOT_FOUND", "El expediente no existe.", requestId);
        var selectable = detail.data.EstadoExpediente == 1;
        return Ok(new ValidarSeleccionExpedienteResponseDto { IdExpediente = id, Seleccionable = selectable, Warnings = selectable ? [] : ["El expediente no esta activo."] }, requestId);
    }

    public AppResponses<ExpedienteCapabilitiesDto> Capabilities(string requestId) => Ok(new ExpedienteCapabilitiesDto { PuedeConsultar = true, PuedeRelacionar = true, PuedeCrear = false, PuedeEditar = false, PuedeVerInstrumentosGlobales = false }, requestId);
    private static AppResponses<T> Ok<T>(T data, string id) => new() { success = true, message = "OK", data = data, errors = [], meta = new AppMeta { Status = "success", RequestId = id } };
    private static AppResponses<T> Fail<T>(string code, string message, string id) => new() { success = false, message = code, errors = [new { Code = code, UserMessage = message, RequestId = id }], meta = new AppMeta { Status = "error", RequestId = id } };
}
