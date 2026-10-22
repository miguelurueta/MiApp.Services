using System.Diagnostics;
using System.Security;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public interface IExpedienteService
{
    Task<AppResponses<PagedResultDto<ExpedienteSearchResultDto>>> SearchAsync(ExpedienteSearchRequestDto request, string alias, string requestId);
    Task<AppResponses<ExpedienteDetalleDto>> GetByIdAsync(int id, string alias, string requestId);
    Task<AppResponses<ValidarSeleccionExpedienteResponseDto>> ValidateAsync(int id, ValidarSeleccionExpedienteRequestDto request, string alias, string requestId);
    Task<AppResponses<ExpedienteAutocompleteResponseDto>> AutocompleteAsync(
        ExpedienteAutocompleteRequestDto request, string alias, string requestId);
    [Obsolete("Use CapabilitiesAsync para propagar CancellationToken.")]
    AppResponses<ExpedienteCapabilitiesDto> Capabilities(string requestId) =>
        CapabilitiesAsync(requestId, CancellationToken.None)
            .ConfigureAwait(false)
            .GetAwaiter()
            .GetResult();
    Task<AppResponses<ExpedienteCapabilitiesDto>> CapabilitiesAsync(
        string requestId, CancellationToken cancellationToken = default);
}

public sealed class ExpedienteService : IExpedienteService
{
    private static readonly HashSet<string> Modules = new(StringComparer.OrdinalIgnoreCase) { "RADICACION", "PRODUCCION", "WORKFLOW", "ALMACENAMIENTO", "MIGRACION" };
    private readonly IExpedienteRepository _repository;
    private readonly ICurrentUserService _currentUser;
    private readonly IInstrumentoArchivisticoScopePolicy _scopePolicy;
    private readonly ILogger<ExpedienteService> _logger;

    public ExpedienteService(
        IExpedienteRepository repository,
        ICurrentUserService currentUser,
        IInstrumentoArchivisticoScopePolicy scopePolicy,
        ILogger<ExpedienteService> logger)
    {
        _repository = repository;
        _currentUser = currentUser;
        _scopePolicy = scopePolicy;
        _logger = logger;
    }

    public async Task<AppResponses<PagedResultDto<ExpedienteSearchResultDto>>> SearchAsync(ExpedienteSearchRequestDto request, string alias, string requestId)
    {
        var limit = Math.Clamp(request.Limit, 1, 50); var offset = Math.Max(0, request.Offset);
        if (string.IsNullOrWhiteSpace(request.Texto)) return Fail<PagedResultDto<ExpedienteSearchResultDto>>("EXPEDIENTE_SEARCH_TEXT_REQUIRED", "El texto de busqueda es requerido.", requestId);
        try { var rows = await _repository.SearchAsync(request.Texto, limit, offset, request.SoloActivos, request.IncluirCerrados, alias); return Ok(new PagedResultDto<ExpedienteSearchResultDto> { Items = rows, Total = rows.Count, Limit = limit, Offset = offset }, requestId); }
        catch { return Fail<PagedResultDto<ExpedienteSearchResultDto>>("EXPEDIENTE_SEARCH_FAILED", "No fue posible consultar los expedientes.", requestId); }
    }

    public async Task<AppResponses<ExpedienteDetalleDto>> GetByIdAsync(int id, string alias, string requestId)
    {
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId;
        if (id <= 0)
            return Fail<ExpedienteDetalleDto>("EXPEDIENTE_ID_INVALID", "El identificador de expediente no es valido.", safeRequestId);
        var timer = Stopwatch.StartNew();
        try
        {
            var row = await _repository.GetByIdAsync(id, alias);
            return row is null
                ? Fail<ExpedienteDetalleDto>("EXPEDIENTE_NOT_FOUND", "El expediente no existe.", safeRequestId)
                : Ok(row, safeRequestId);
        }
        catch (Exception exception)
        {
            var diagnostic = ExpedienteDetailDiagnostic.From(exception);
            // Identity is diagnostic context only; failure to resolve it cannot change GET semantics.
            int? userId = null;
            try { if (_currentUser.UsuarioIdInt is > 0 and var resolved) userId = resolved; }
            catch { /* Keep the principal read failure. */ }
            if (userId is { } knownUser)
                _logger.LogError(
                    "Read expediente failed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
                    safeRequestId, knownUser, diagnostic.Stage, diagnostic.Operation, diagnostic.TechnicalCode,
                    diagnostic.TechnicalDetail, timer.Elapsed.TotalMilliseconds, "EXPEDIENTE_READ_FAILED", "error");
            else
                _logger.LogError(
                    "Read expediente failed RequestId {RequestId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
                    safeRequestId, diagnostic.Stage, diagnostic.Operation, diagnostic.TechnicalCode,
                    diagnostic.TechnicalDetail, timer.Elapsed.TotalMilliseconds, "EXPEDIENTE_READ_FAILED", "error");
            var response = Fail<ExpedienteDetalleDto>("EXPEDIENTE_READ_FAILED", "No fue posible consultar el expediente.", safeRequestId);
            response.meta!.Metadata = diagnostic.ToMetadata();
            return response;
        }
    }

    public async Task<AppResponses<ValidarSeleccionExpedienteResponseDto>> ValidateAsync(int id, ValidarSeleccionExpedienteRequestDto request, string alias, string requestId)
    {
        if (!Modules.Contains(request.ModuloOrigen?.Trim() ?? "")) return Fail<ValidarSeleccionExpedienteResponseDto>("EXPEDIENTE_MODULE_INVALID", "El modulo de origen no esta permitido.", requestId);
        var detail = await GetByIdAsync(id, alias, requestId);
        if (!detail.success) return Fail<ValidarSeleccionExpedienteResponseDto>("EXPEDIENTE_NOT_FOUND", "El expediente no existe.", requestId);
        var selectable = detail.data.EstadoExpediente == 1;
        return Ok(new ValidarSeleccionExpedienteResponseDto { IdExpediente = id, Seleccionable = selectable, Warnings = selectable ? [] : ["El expediente no esta activo."] }, requestId);
    }

    public async Task<AppResponses<ExpedienteAutocompleteResponseDto>> AutocompleteAsync(
        ExpedienteAutocompleteRequestDto request, string alias, string requestId)
    {
        var text = request.Texto?.Trim() ?? string.Empty;
        if (text.Length < 2)
            return Fail<ExpedienteAutocompleteResponseDto>("EXPEDIENTE_AUTOCOMPLETE_TEXT_INVALID", "Ingrese al menos dos caracteres.", requestId);
        if (!_currentUser.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES))
            return Fail<ExpedienteAutocompleteResponseDto>("EXPEDIENTE_CREATE_FORBIDDEN", "No tiene permiso para registrar expedientes.", requestId);

        try
        {
            var scope = await _scopePolicy.ResolveAsync(alias);
            var limit = Math.Clamp(request.Limite, 1, 20);
            var result = await _repository.AutocompleteAsync(request.Campo, text, limit,
                scope.EsGlobal ? null : scope.AuthorizedAreaIds, alias);
            _logger.LogInformation(
                "Expediente autocomplete completed RequestId {RequestId} Campo {Campo} Limit {Limit} ResultCount {ResultCount}",
                requestId, request.Campo, limit, result.Items.Count);
            return Ok(new ExpedienteAutocompleteResponseDto
            {
                Campo = request.Campo,
                Items = result.Items,
                HasMore = result.HasMore
            }, requestId);
        }
        catch (UnauthorizedAccessException)
        {
            return Fail<ExpedienteAutocompleteResponseDto>("EXPEDIENTE_SCOPE_FORBIDDEN", "No fue posible resolver el alcance autorizado.", requestId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Expediente autocomplete failed RequestId {RequestId} Campo {Campo}",
                requestId, request.Campo);
            return Fail<ExpedienteAutocompleteResponseDto>("EXPEDIENTE_AUTOCOMPLETE_FAILED", "No fue posible consultar sugerencias.", requestId);
        }
    }

    public async Task<AppResponses<ExpedienteCapabilitiesDto>> CapabilitiesAsync(
        string requestId, CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();
        var safeRequestId = ExpedienteCapabilitiesErrorResponseFactory.EnsureRequestId(requestId);
        var stage = "claims";
        var userId = 0;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            userId = _currentUser.ResolveUsuarioIdOrThrow();
            var alias = _currentUser.ResolveAliasOrThrow();
            var canCreate = _currentUser.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES);
            var canManage = _currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION);
            var canEdit = canManage || _currentUser.HasPermission(DocuArchiPermissionsGD.GA_EDITA_EXPEDIENTES);

            stage = "scope";
            var scope = await _scopePolicy.ResolveAsync(alias).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (scope.ScopeEfectivo is not ("GLOBAL" or "AREAS_AUTORIZADAS"))
                throw new UnauthorizedAccessException(ExpedienteCapabilitiesErrorCatalog.ScopeUnresolved);

            var response = Ok(new ExpedienteCapabilitiesDto
            {
                PuedeConsultar = true,
                PuedeRelacionar = true,
                PuedeCrear = canCreate,
                PuedeEditar = canEdit,
                PuedeVerInstrumentosGlobales = canManage,
                ScopeInstrumentos = scope.ScopeEfectivo
            }, safeRequestId);

            LogCompletion(safeRequestId, userId, "completed", timer, "NONE", "success", 200);
            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            LogCompletion(safeRequestId, userId, stage, timer, "REQUEST_CANCELLED", "cancelled", 499);
            throw;
        }
        catch (SecurityException ex)
        {
            _logger.LogWarning(ex,
                "Expediente capabilities rejected RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage}",
                safeRequestId, userId, stage);
            return Failure(ExpedienteCapabilitiesErrorCatalog.ContextInvalid, safeRequestId,
                userId, stage, timer, ex);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(ex,
                "Expediente capabilities scope rejected RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage}",
                safeRequestId, userId, stage);
            return Failure(ExpedienteCapabilitiesErrorCatalog.ScopeUnresolved, safeRequestId,
                userId, stage, timer, ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Expediente capabilities failed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage}",
                safeRequestId, userId, stage);
            return Failure(ExpedienteCapabilitiesErrorCatalog.UnexpectedError, safeRequestId,
                userId, stage, timer, ex);
        }
    }

    private AppResponses<ExpedienteCapabilitiesDto> Failure(
        string code, string requestId, int userId, string stage, Stopwatch timer, Exception exception)
    {
        var descriptor = ExpedienteCapabilitiesErrorCatalog.Resolve(code);
        LogCompletion(requestId, userId, stage, timer, descriptor.Code,
            descriptor.MetaStatus, descriptor.HttpStatus);
        return ExpedienteCapabilitiesErrorResponseFactory.Build(code, requestId, exception.Message);
    }

    private void LogCompletion(
        string requestId, int userId, string stage, Stopwatch timer,
        string errorCode, string metaStatus, int httpStatus) =>
        _logger.LogInformation(
            "Expediente capabilities completed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus}",
            requestId, userId, stage, timer.Elapsed.TotalMilliseconds, errorCode, metaStatus, httpStatus);

    private static AppResponses<T> Ok<T>(T data, string id) => new() { success = true, message = "OK", data = data, errors = [], meta = new AppMeta { Status = "success", RequestId = id } };
    private static AppResponses<T> Fail<T>(string code, string message, string id) => new() { success = false, message = code, errors = [new { Code = code, UserMessage = message, RequestId = id }], meta = new AppMeta { Status = "error", RequestId = id } };
}
