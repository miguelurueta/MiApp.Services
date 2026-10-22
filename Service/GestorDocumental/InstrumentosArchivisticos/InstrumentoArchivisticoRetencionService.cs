using System.Diagnostics;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public sealed class InstrumentoArchivisticoRetencionService : IInstrumentoArchivisticoRetencionService
{
    private readonly IInstrumentoArchivisticoRetencionRepository _repository;
    private readonly IInstrumentoArchivisticoRepository _instrumentRepository;
    private readonly IInstrumentoArchivisticoScopePolicy _scopePolicy;
    private readonly ILogger<InstrumentoArchivisticoRetencionService> _logger;

    public InstrumentoArchivisticoRetencionService(
        IInstrumentoArchivisticoRetencionRepository repository,
        IInstrumentoArchivisticoRepository instrumentRepository,
        IInstrumentoArchivisticoScopePolicy scopePolicy,
        ILogger<InstrumentoArchivisticoRetencionService> logger)
    {
        _repository = repository;
        _instrumentRepository = instrumentRepository;
        _scopePolicy = scopePolicy;
        _logger = logger;
    }

    public async Task<AppResponses<InstrumentoArchivisticoRetencionDto>> CalculateAsync(
        int idInstrumento,
        int idSerie,
        int? idSubSerie,
        string fechaBase,
        string alias,
        int usuarioId,
        string requestId)
    {
        var timer = Stopwatch.StartNew();
        var validation = Validate(idInstrumento, idSerie, idSubSerie, fechaBase, alias, usuarioId, requestId);
        if (validation.Error is not null)
            return Complete(validation.Error, usuarioId, requestId, timer);

        try
        {
            var scope = await _scopePolicy.ResolveAsync(alias);
            var visibleInstrument = await _instrumentRepository.GetByIdAsync(idInstrumento, alias);
            if (visibleInstrument is null || (!scope.EsGlobal && visibleInstrument.IdOrganigrama != scope.IdOrganigrama))
                return Complete(Failure(InstrumentoArchivisticoErrorCatalog.NotFound, requestId), usuarioId, requestId, timer);
            var instrument = await _repository.GetInstrumentAsync(idInstrumento, alias);
            if (instrument is null)
                return Complete(Failure(InstrumentoArchivisticoErrorCatalog.NotFound, requestId), usuarioId, requestId, timer);

            if (instrument.IdTipoInstrumento is not (1 or 2))
                return Complete(Failure(InstrumentoArchivisticoErrorCatalog.TypeUnsupported, requestId), usuarioId, requestId, timer);

            var series = await _repository.GetSeriesRetentionAsync(idInstrumento, idSerie, alias);
            if (series is null)
                return Complete(Failure(InstrumentoArchivisticoErrorCatalog.SeriesNotFound, requestId), usuarioId, requestId, timer);

            var configuration = idSubSerie.HasValue
                ? await _repository.GetSubSeriesRetentionAsync(idSerie, idSubSerie.Value, alias)
                : series;

            if (configuration is null)
            {
                return Complete(
                    Failure(InstrumentoArchivisticoErrorCatalog.SubSeriesNotFound, requestId),
                    usuarioId,
                    requestId,
                    timer);
            }

            var dto = InstrumentoArchivisticoRetencionRules.Calculate(
                idInstrumento,
                instrument.IdTipoInstrumento,
                idSerie,
                idSubSerie,
                validation.FechaBase,
                configuration);
            var response = new AppResponses<InstrumentoArchivisticoRetencionDto>
            {
                success = true,
                message = dto.Warnings.Count == 0 ? "OK" : "La serie o subserie no registra tiempos de retención.",
                data = dto,
                errors = [],
                meta = new AppMeta
                {
                    Status = dto.Warnings.Count == 0 ? "success" : "warning",
                    RequestId = requestId
                }
            };
            return Complete(response, usuarioId, requestId, timer);
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogWarning(
                "Instrument retention scope failed. RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode}",
                requestId, usuarioId, "scope", timer.Elapsed.TotalMilliseconds,
                InstrumentoArchivisticoErrorCatalog.ScopeUnresolved);
            return Failure(InstrumentoArchivisticoErrorCatalog.ScopeUnresolved, requestId, ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                "Instrument retention failed. RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} ExceptionType {ExceptionType}",
                requestId, usuarioId, "calculate", timer.Elapsed.TotalMilliseconds,
                InstrumentoArchivisticoErrorCatalog.RetentionReadFailed, "error", ex.GetType().Name);
            return Failure(InstrumentoArchivisticoErrorCatalog.RetentionReadFailed, requestId, ex.Message);
        }
    }

    private static (DateTime FechaBase, AppResponses<InstrumentoArchivisticoRetencionDto>? Error) Validate(
        int idInstrumento, int idSerie, int? idSubSerie, string fechaBase,
        string alias, int usuarioId, string requestId)
    {
        if (idInstrumento <= 0) return (default, Failure(InstrumentoArchivisticoErrorCatalog.IdInvalid, requestId));
        if (idSerie <= 0) return (default, Failure(InstrumentoArchivisticoErrorCatalog.SeriesIdInvalid, requestId));
        if (idSubSerie is <= 0) return (default, Failure(InstrumentoArchivisticoErrorCatalog.SubSeriesIdInvalid, requestId));
        if (string.IsNullOrWhiteSpace(fechaBase)) return (default, Failure(InstrumentoArchivisticoErrorCatalog.FechaBaseRequired, requestId));
        if (!InstrumentoArchivisticoRetencionRules.TryParseFechaBase(fechaBase, out var parsed))
            return (default, Failure(InstrumentoArchivisticoErrorCatalog.FechaBaseInvalid, requestId));
        if (string.IsNullOrWhiteSpace(alias) || usuarioId <= 0)
            return (default, Failure(InstrumentoArchivisticoErrorCatalog.ContextUnresolved, requestId));
        return (parsed, null);
    }

    private AppResponses<InstrumentoArchivisticoRetencionDto> Complete(
        AppResponses<InstrumentoArchivisticoRetencionDto> response,
        int usuarioId,
        string requestId,
        Stopwatch timer)
    {
        var code = response.success
            ? "NONE"
            : response.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code ?? "UNKNOWN";
        _logger.LogInformation(
            "Instrument retention completed. RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
            requestId, usuarioId, "completed", timer.Elapsed.TotalMilliseconds, code, response.meta?.Status ?? "unknown");
        return response;
    }

    private static AppResponses<InstrumentoArchivisticoRetencionDto> Failure(
        string code,
        string requestId,
        string? technicalDetail = null) =>
        InstrumentoArchivisticoErrorResponseFactory.Build<InstrumentoArchivisticoRetencionDto>(code, requestId, technicalDetail);
}
