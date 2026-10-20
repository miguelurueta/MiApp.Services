using System.Diagnostics;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public interface IExpedienteEditModelService
{
    Task<AppResponses<ExpedienteEditModelDto>> GetAsync(int idExpediente, string alias, string requestId,
        CancellationToken cancellationToken = default);
}

public interface IEditarExpedienteUseCase
{
    Task<AppResponses<EditarExpedienteResponseDto>> ExecuteAsync(
        int idExpediente, EditarExpedienteRequestDto request, string ipAddress, string requestId,
        CancellationToken cancellationToken = default);
}

public interface IExpedienteUpdateValidator
{
    (string Code, string Message)? Validate(EditarExpedienteRequestDto request);
}

public interface IExpedientePermissionPolicy
{
    bool CanEdit();
    bool CanManage();
}

public interface IExpedienteEstadoPolicy
{
    bool IsEditable(ExpedienteEditRecord expediente);
}

public interface IExpedienteOwnershipPolicy
{
    bool CanEdit(ExpedienteEditRecord expediente, int usuarioId, bool manager);
}

public interface IExpedienteAutoRegistroPolicy
{
    bool IsBlocked(ExpedienteEditRecord expediente);
}

public interface IExpedienteRetencionService
{
    Task<(DateTime? Gestion, DateTime? Central, string? ErrorCode)> CalculateAsync(
        EditarExpedienteRequestDto request, string alias);
}

public sealed class ExpedienteUpdateValidator : IExpedienteUpdateValidator
{
    public (string Code, string Message)? Validate(EditarExpedienteRequestDto request)
    {
        if (string.IsNullOrWhiteSpace(request.RowVersion))
            return ("EXPEDIENTE_EDIT_ROW_VERSION_REQUIRED", "La versión del expediente es obligatoria.");
        if (!ExpedienteRowVersionCodec.TryDecode(request.RowVersion, out _))
            return ("EXPEDIENTE_EDIT_ROW_VERSION_INVALID", "La versión del expediente no es válida.");
        if (request.IsProvided(nameof(request.NombreExpediente)) &&
            (string.IsNullOrWhiteSpace(request.NombreExpediente) || request.NombreExpediente.Length > 70))
            return ("EXPEDIENTE_EDIT_NAME_INVALID", "El nombre informado debe contener texto y admite máximo 70 caracteres.");
        if (request.AliasExpediente?.Trim().Length > 120)
            return ("EXPEDIENTE_EDIT_ALIAS_INVALID", "El alias admite máximo 120 caracteres.");
        if (request.IdTipoExpediente <= 0 || request.IdTipoUnidadDocumental <= 0
            || request.IdInstrumento <= 0 || request.IdCiclo <= 0 || request.IdOrganigrama <= 0
            || request.IdArea <= 0 || request.IdSerie <= 0 || request.IdSubSerie is <= 0
            || request.IdFondo is <= 0 || request.IdUnidadConservacion is <= 0)
            return ("EXPEDIENTE_EDIT_REQUEST_INVALID", "Los identificadores informados deben ser positivos.");
        if (request.NombreResponsable?.Trim().Length > 255
            || request.IdentificacionResponsable?.Trim().Length > 120)
            return ("EXPEDIENTE_EDIT_RESPONSIBLE_INVALID", "Los datos textuales del responsable exceden la longitud permitida.");
        if (request.IdentificacionSolicitante?.Length > 60)
            return ("EXPEDIENTE_EDIT_REQUEST_INVALID", "La identificación del solicitante admite máximo 60 caracteres.");
        if (request.FechaExtremaInicial.Year < 1000 || request.FechaExtremaFinal?.Year < 1000
            || request.FechaExtremaFinal < request.FechaExtremaInicial)
            return ("EXPEDIENTE_EDIT_DATES_INVALID", "Las fechas extremas no son válidas.");
        if (request.NumeroFolios is < 0)
            return ("EXPEDIENTE_EDIT_FOLIOS_INVALID", "El número de folios no puede ser negativo.");
        return null;
    }
}

public sealed class ExpedientePermissionPolicy(ICurrentUserService currentUser) : IExpedientePermissionPolicy
{
    public bool CanEdit() => CanManage() || currentUser.HasPermission(DocuArchiPermissionsGD.GA_EDITA_EXPEDIENTES);
    public bool CanManage() => currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION);
}

public sealed class ExpedienteEstadoPolicy : IExpedienteEstadoPolicy
{
    public bool IsEditable(ExpedienteEditRecord expediente) =>
        expediente.EstadoExpediente == 1;
}

public sealed class ExpedienteOwnershipPolicy : IExpedienteOwnershipPolicy
{
    public bool CanEdit(ExpedienteEditRecord expediente, int usuarioId, bool manager) =>
        manager || expediente.EstadoPublico != 2 || expediente.IdUsuarioGestion == usuarioId;
}

public sealed class ExpedienteAutoRegistroPolicy : IExpedienteAutoRegistroPolicy
{
    public bool IsBlocked(ExpedienteEditRecord expediente) => expediente.IdAutoRegistro.GetValueOrDefault() != 0;
}

public sealed class ExpedienteRetencionService(
    IInstrumentoArchivisticoRetencionRepository retention) : IExpedienteRetencionService
{
    public async Task<(DateTime? Gestion, DateTime? Central, string? ErrorCode)> CalculateAsync(
        EditarExpedienteRequestDto request, string alias)
    {
        var instrument = await retention.GetInstrumentAsync(request.IdInstrumento, alias);
        if (instrument is null || instrument.EstadoInstrumento != 1)
            return (null, null, "EXPEDIENTE_EDIT_INSTRUMENT_NOT_FOUND");

        var configuration = request.IdSubSerie is > 0
            ? await retention.GetSubSeriesRetentionAsync(request.IdSerie, request.IdSubSerie.Value, alias)
            : await retention.GetSeriesRetentionAsync(request.IdInstrumento, request.IdSerie, alias);
        if (configuration is null)
            return (null, null, "EXPEDIENTE_EDIT_CLASSIFICATION_INVALID");

        InstrumentoArchivisticoRetencionDto calculated;
        try
        {
            calculated = InstrumentoArchivisticoRetencionRules.Calculate(request.IdInstrumento,
                instrument.IdTipoInstrumento, request.IdSerie, request.IdSubSerie,
                request.FechaExtremaInicial.Date, configuration);
        }
        catch (ArgumentOutOfRangeException)
        {
            return (null, null, "EXPEDIENTE_EDIT_DATES_INVALID");
        }
        return calculated.Warnings.Count > 0
            ? (null, null, "EXPEDIENTE_EDIT_RETENTION_NOT_CONFIGURED")
            : (calculated.FechaRetencionGestion, calculated.FechaRetencionCentral, null);
    }
}

public sealed class ExpedienteEditModelService(
    IExpedienteWriteRepository repository,
    IExpedienteCatalogService catalogs,
    IInstrumentoArchivisticoQueryService instruments,
    IExpedienteCycleContextService cycleContext,
    IExpedientePermissionPolicy permissionPolicy,
    IExpedienteEstadoPolicy estadoPolicy,
    IExpedienteOwnershipPolicy ownershipPolicy,
    IExpedienteAutoRegistroPolicy autoRegistroPolicy,
    ICurrentUserService currentUser,
    ILogger<ExpedienteEditModelService>? logger = null) : IExpedienteEditModelService
{
    public async Task<AppResponses<ExpedienteEditModelDto>> GetAsync(int idExpediente, string alias, string requestId,
        CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();
        var stage = "validate";
        int? usuarioId = null;
        AppResponses<ExpedienteEditModelDto> Reject(string code)
        {
            var descriptor = EditarExpedienteErrorCatalog.Resolve(code);
            logger?.LogWarning(
                "Edit model outcome RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds, descriptor.Code,
                descriptor.MetaStatus, descriptor.HttpStatus);
            return Fail<ExpedienteEditModelDto>(code, requestId);
        }

        if (idExpediente <= 0)
            return Reject("EXPEDIENTE_EDIT_REQUEST_INVALID");

        try
        {
            stage = "load";
            var expediente = await repository.GetForEditAsync(idExpediente, alias, cancellationToken);
            if (expediente is null)
                return Reject("EXPEDIENTE_EDIT_NOT_FOUND");
            if (expediente.IdOrganigrama is not > 0)
                return Reject("EXPEDIENTE_EDIT_ORGANIZATION_INVALID");
            if (expediente.FechaRegistro is null)
                return Reject("EXPEDIENTE_EDIT_FAILED");

            usuarioId = currentUser.ResolveUsuarioIdOrThrow();
            var manager = permissionPolicy.CanManage();
            var reasons = new List<string>();
            var readOnly = new List<string>();
            if (!permissionPolicy.CanEdit()) reasons.Add("permiso");
            if (autoRegistroPolicy.IsBlocked(expediente)) reasons.Add("autoRegistro");
            if (!estadoPolicy.IsEditable(expediente)) reasons.Add("estadoExpediente");
            if (!ownershipPolicy.CanEdit(expediente, usuarioId.Value, manager)) reasons.Add("propietario");
            if (reasons.Count > 0) readOnly.AddRange(["clasificacion", "responsable", "fechas", "metadatos"]);

            stage = "catalogs";
            var instrumentResult = await instruments.ListAsync(true, alias, requestId);
            var types = await catalogs.ListExpedienteTypesAsync(alias, requestId);
            var documentTypes = await catalogs.ListDocumentUnitTypesAsync(alias, requestId);
            var units = await catalogs.ListConservationUnitTypesAsync(alias, requestId);
            var fondos = await catalogs.ListFondosAsync(alias, requestId);
            var orgs = await catalogs.ListOrganigramasAsync(alias, requestId);
            var areas = expediente.IdOrganigrama is > 0
                ? await catalogs.ListAreasAsync(expediente.IdOrganigrama.Value, alias, requestId)
                : Responses.Ok<IReadOnlyList<AreaOrganicaDto>>([], requestId);
            var visibleInstruments = instrumentResult.data ?? Array.Empty<InstrumentoArchivisticoDto>();
            var cycles = instrumentResult.success
                ? await cycleContext.ListForInstrumentsAsync(visibleInstruments, alias, requestId)
                : Responses.Fail<IReadOnlyList<CicloArchivoDto>>(
                    "ARCHIVE_CYCLE_CATALOG_FAILED", "No fue posible consultar los ciclos de archivo.", requestId);
            if (!types.success || !documentTypes.success || !units.success || !fondos.success
                || !cycles.success || !orgs.success || !areas.success || !instrumentResult.success)
                return Reject("EXPEDIENTE_EDIT_FAILED");

            if (expediente.IdInstrumento is > 0
                && visibleInstruments.All(x => x.IdInstrumento != expediente.IdInstrumento.Value))
                return Reject("EXPEDIENTE_EDIT_INSTRUMENT_NOT_FOUND");

            if (expediente.IdInstrumento is > 0 && expediente.IdCiclo is > 0
                && cycles.data.All(x => x.IdInstrumento != expediente.IdInstrumento.Value
                    || x.IdCiclo != expediente.IdCiclo.Value))
                return Reject("EXPEDIENTE_EDIT_REFERENCE_INVALID");

            var response = Responses.Ok(new ExpedienteEditModelDto
            {
                Expediente = ToDto(expediente),
                Capabilities = new ExpedienteEditCapabilitiesDto
                {
                    PuedeEditar = reasons.Count == 0,
                    PuedeCambiarClasificacion = reasons.Count == 0,
                    PuedeCambiarResponsable = reasons.Count == 0,
                    CamposSoloLectura = readOnly,
                    RazonesBloqueo = reasons
                },
                TiposExpediente = types.data,
                TiposUnidadDocumental = documentTypes.data,
                UnidadesConservacion = units.data,
                Fondos = fondos.data,
                Ciclos = cycles.data,
                Organigramas = orgs.data,
                AreasIniciales = areas.data,
                InstrumentosIniciales = visibleInstruments
            }, requestId);
            logger?.LogInformation(
                "Edit model outcome RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus}",
                requestId, usuarioId, "completed", timer.Elapsed.TotalMilliseconds, "NONE", "success", 200);
            return response;
        }
        catch (UnauthorizedAccessException ex)
        {
            stage = "authorize";
            logger?.LogWarning(
                "Edit model denied RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus} ExceptionType {ExceptionType}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds,
                "EXPEDIENTE_EDIT_SCOPE_FORBIDDEN", "forbidden", 403, ex.GetType().Name);
            return Fail<ExpedienteEditModelDto>("EXPEDIENTE_EDIT_SCOPE_FORBIDDEN", requestId);
        }
        catch (Exception ex)
        {
            logger?.LogError(
                "Edit model failed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus} ExceptionType {ExceptionType}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds,
                "EXPEDIENTE_EDIT_FAILED", "error", 500, ex.GetType().Name);
            return Fail<ExpedienteEditModelDto>("EXPEDIENTE_EDIT_FAILED", requestId);
        }
    }

    private static ExpedienteEditDetalleDto ToDto(ExpedienteEditRecord row) => new()
    {
        IdExpediente = row.IdExpediente,
        CodigoUnico = row.CodigoUnico,
        NombreExpediente = row.NombreExpediente,
        AliasExpediente = row.AliasExpediente,
        EstadoExpediente = row.EstadoExpediente,
        EstadoPublico = row.EstadoPublico,
        IdTipoExpediente = row.IdTipoExpediente,
        IdTipoUnidadDocumental = row.IdTipoUnidadDocumental,
        IdInstrumento = row.IdInstrumento,
        IdCiclo = row.IdCiclo,
        IdFondo = row.IdFondo,
        IdOrganigrama = row.IdOrganigrama,
        IdArea = row.IdArea,
        IdSerie = row.IdSerie,
        IdSubSerie = row.IdSubSerie,
        FechaExtremaInicial = row.FechaExtremaInicial,
        FechaExtremaFinal = row.FechaExtremaFinal,
        NumeroFolios = row.NumeroFolios,
        NombreResponsable = row.NombreResponsable,
        IdentificacionResponsable = row.IdentificacionResponsable,
        IdUnidadConservacion = row.IdUnidadConservacion,
        FechaRetencionGestion = row.FechaRetencionGestion,
        FechaRetencionCentral = row.FechaRetencionCentral,
        TemaExpediente = row.TemaExpediente,
        AsuntoExpediente = row.AsuntoExpediente,
        ObservacionExpediente = row.ObservacionExpediente,
        NombreSolicitante = row.NombreSolicitante,
        IdentificacionSolicitante = row.IdentificacionSolicitante,
        PaginasDigitalizadas = row.PaginasDigitalizadas,
        DocumentosElectronicos = row.DocumentosElectronicos,
        RowVersion = BuildRowVersion(row)
    };

    private static AppResponses<T> Fail<T>(string code, string requestId) =>
        EditarExpedienteErrorResponseFactory.Build<T>(code, requestId);

    internal static string BuildRowVersion(ExpedienteEditRecord row) =>
        ExpedienteRowVersionCodec.Encode(row.FechaRegistro
            ?? throw new InvalidOperationException("EXPEDIENTE_EDIT_VERSION_MISSING"));
}

public sealed class EditarExpedienteUseCase(
    ICurrentUserService currentUser,
    IInstrumentoArchivisticoScopePolicy scopePolicy,
    IExpedienteWriteRepository repository,
    IExpedienteUpdateValidator validator,
    IExpedientePermissionPolicy permissionPolicy,
    IExpedienteEstadoPolicy estadoPolicy,
    IExpedienteOwnershipPolicy ownershipPolicy,
    IExpedienteAutoRegistroPolicy autoRegistroPolicy,
    IExpedienteRetencionService retencionService,
    ILogger<EditarExpedienteUseCase> logger) : IEditarExpedienteUseCase
{
    public async Task<AppResponses<EditarExpedienteResponseDto>> ExecuteAsync(
        int idExpediente, EditarExpedienteRequestDto request, string ipAddress, string requestId,
        CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();
        var stage = "authorize";
        int? usuarioId = null;
        AppResponses<EditarExpedienteResponseDto> Reject(string code, string? message = null)
        {
            var descriptor = EditarExpedienteErrorCatalog.Resolve(code);
            logger.LogWarning(
                "Edit expediente outcome RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds, descriptor.Code,
                descriptor.MetaStatus, descriptor.HttpStatus);
            return Fail(code, requestId, message);
        }

        try
        {
            if (idExpediente <= 0)
                return Reject("EXPEDIENTE_EDIT_REQUEST_INVALID");
            if (!permissionPolicy.CanEdit())
                return Reject("EXPEDIENTE_EDIT_FORBIDDEN");

            var userId = currentUser.ResolveUsuarioIdOrThrow();
            usuarioId = userId;
            var alias = currentUser.ResolveAliasOrThrow();
            var login = currentUser.ResolveLoginOrThrow();
            if (!int.TryParse(currentUser.GetClaimValue(DocuArchiClaimTypes.empresaId), out var companyId) || companyId <= 0)
                return Reject("EXPEDIENTE_EDIT_CONTEXT_INVALID");

            var contractError = validator.Validate(request);
            if (contractError is not null)
                return Reject(contractError.Value.Code, contractError.Value.Message);
            if (!ExpedienteRowVersionCodec.TryDecode(request.RowVersion, out var expectedVersion))
                return Reject("EXPEDIENTE_EDIT_ROW_VERSION_INVALID");

            stage = "load";
            var expediente = await repository.GetForEditAsync(idExpediente, alias, cancellationToken);
            if (expediente is null)
                return Reject("EXPEDIENTE_EDIT_NOT_FOUND");
            if (expediente.FechaRegistro is null || expediente.FechaRegistro.Value.Ticks != expectedVersion.Ticks)
                return Reject("EXPEDIENTE_EDIT_CONCURRENCY");
            if (autoRegistroPolicy.IsBlocked(expediente))
                return Reject("EXPEDIENTE_EDIT_AUTOREG_BLOCKED");
            if (!estadoPolicy.IsEditable(expediente))
                return Reject("EXPEDIENTE_EDIT_STATE_BLOCKED");
            if (!ownershipPolicy.CanEdit(expediente, userId, permissionPolicy.CanManage()))
                return Reject("EXPEDIENTE_EDIT_OWNER_BLOCKED");

            var supplied = request;
            request = PreserveOmittedValues(request, expediente);
            if (request.FechaExtremaFinal < request.FechaExtremaInicial)
                return Reject("EXPEDIENTE_EDIT_DATES_INVALID");

            stage = "scope";
            var scope = await scopePolicy.ResolveAsync(alias);
            if (!scope.EsGlobal && (scope.IdOrganigrama != request.IdOrganigrama
                || scope.AuthorizedAreaIds?.Contains(request.IdArea) != true))
                return Reject("EXPEDIENTE_EDIT_SCOPE_FORBIDDEN");

            stage = "retention";
            var retention = await retencionService.CalculateAsync(request, alias);
            if (!string.IsNullOrWhiteSpace(retention.ErrorCode))
                return Reject(retention.ErrorCode);

            stage = "lookup";
            var lookup = await repository.ResolveLookupAsync(request.IdTipoExpediente,
                request.IdTipoUnidadDocumental, request.IdInstrumento, request.IdCiclo,
                request.IdFondo, request.IdOrganigrama, request.IdArea, request.IdSerie,
                request.IdSubSerie, request.IdUnidadConservacion,
                companyId, userId, alias, cancellationToken);
            if (lookup is null)
                return Reject("EXPEDIENTE_EDIT_REFERENCE_INVALID");

            stage = "transaction";
            var command = new ExpedienteEditCommand(idExpediente, userId, companyId, login,
                string.IsNullOrWhiteSpace(ipAddress) ? "unknown" : ipAddress,
                supplied.IsProvided(nameof(request.NombreExpediente)) ? request.NombreExpediente!.Trim() : expediente.CodigoUnico,
                supplied.IsProvided(nameof(request.AliasExpediente)) ? Normalize(request.AliasExpediente) : expediente.AliasExpediente,
                request.IdTipoExpediente, request.IdTipoUnidadDocumental, request.IdInstrumento,
                request.IdCiclo, request.IdFondo, request.IdOrganigrama, request.IdArea,
                request.IdSerie, request.IdSubSerie, request.FechaExtremaInicial.Date,
                request.FechaExtremaFinal?.Date, request.NumeroFolios ?? 0,
                request.IdUnidadConservacion,
                retention.Gestion, retention.Central, expectedVersion,
                supplied.IsProvided(nameof(request.NombreResponsable)) ? Normalize(request.NombreResponsable) : expediente.NombreResponsable,
                supplied.IsProvided(nameof(request.IdentificacionResponsable)) ? Normalize(request.IdentificacionResponsable) : expediente.IdentificacionResponsable,
                lookup, CodigoUnico: expediente.CodigoUnico,
                Descriptions: new ExpedienteDescriptionWrite(request.TemaExpediente, request.AsuntoExpediente,
                    request.ObservacionExpediente, supplied.IsProvided(nameof(request.NombreSolicitante)) ? Normalize(request.NombreSolicitante) : expediente.NombreSolicitante, supplied.IsProvided(nameof(request.IdentificacionSolicitante)) ? Normalize(request.IdentificacionSolicitante) : expediente.IdentificacionSolicitante));
            var result = await repository.UpdateAsync(command, alias, cancellationToken);
            if (!result.Updated)
                return Reject("EXPEDIENTE_EDIT_CONCURRENCY");

            logger.LogInformation("Edit expediente outcome RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus}",
                requestId, userId, "completed", timer.Elapsed.TotalMilliseconds, "NONE", "success", 200);
            return Responses.Ok(new EditarExpedienteResponseDto
            {
                IdExpediente = result.IdExpediente,
                CodigoUnico = result.CodigoUnico,
                Actualizado = result.Updated
            }, requestId);
        }
        catch (UnauthorizedAccessException ex)
        {
            logger.LogWarning("Edit expediente denied RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus} ExceptionType {ExceptionType}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds,
                "EXPEDIENTE_EDIT_SCOPE_FORBIDDEN", "forbidden", 403, ex.GetType().Name);
            return Fail("EXPEDIENTE_EDIT_SCOPE_FORBIDDEN", requestId);
        }
        catch (Exception ex)
        {
            logger.LogError("Edit expediente failed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} HttpStatus {HttpStatus} ExceptionType {ExceptionType}",
                requestId, usuarioId, stage, timer.Elapsed.TotalMilliseconds,
                "EXPEDIENTE_EDIT_FAILED", "error", 500, ex.GetType().Name);
            return Fail("EXPEDIENTE_EDIT_FAILED", requestId);
        }
    }

    internal static EditarExpedienteRequestDto PreserveOmittedValues(EditarExpedienteRequestDto request, ExpedienteEditRecord row) => new()
    {
        IdTipoExpediente = request.IdTipoExpediente,
        IdTipoUnidadDocumental = request.IdTipoUnidadDocumental,
        IdInstrumento = request.IdInstrumento,
        IdCiclo = request.IdCiclo,
        IdOrganigrama = request.IdOrganigrama,
        IdArea = request.IdArea,
        IdSerie = request.IdSerie,
        FechaExtremaInicial = request.FechaExtremaInicial,
        RowVersion = request.RowVersion,
        NombreExpediente = request.IsProvided(nameof(request.NombreExpediente)) ? request.NombreExpediente : row.CodigoUnico,
        AliasExpediente = request.IsProvided(nameof(request.AliasExpediente)) ? request.AliasExpediente : row.AliasExpediente,
        IdFondo = request.IsProvided(nameof(request.IdFondo)) ? request.IdFondo : row.IdFondo,
        IdSubSerie = request.IsProvided(nameof(request.IdSubSerie)) ? request.IdSubSerie : row.IdSubSerie,
        IdUnidadConservacion = request.IsProvided(nameof(request.IdUnidadConservacion)) ? request.IdUnidadConservacion : row.IdUnidadConservacion,
        FechaExtremaFinal = request.IsProvided(nameof(request.FechaExtremaFinal)) ? request.FechaExtremaFinal : row.FechaExtremaFinal,
        NumeroFolios = request.IsProvided(nameof(request.NumeroFolios)) ? request.NumeroFolios : row.NumeroFolios,
        NombreResponsable = request.IsProvided(nameof(request.NombreResponsable)) ? request.NombreResponsable : row.NombreResponsable,
        IdentificacionResponsable = request.IsProvided(nameof(request.IdentificacionResponsable)) ? request.IdentificacionResponsable : row.IdentificacionResponsable,
        TemaExpediente = request.IsProvided(nameof(request.TemaExpediente)) ? request.TemaExpediente : row.TemaExpediente,
        AsuntoExpediente = request.IsProvided(nameof(request.AsuntoExpediente)) ? request.AsuntoExpediente : row.AsuntoExpediente,
        ObservacionExpediente = request.IsProvided(nameof(request.ObservacionExpediente)) ? request.ObservacionExpediente : row.ObservacionExpediente,
        NombreSolicitante = request.IsProvided(nameof(request.NombreSolicitante)) ? request.NombreSolicitante : row.NombreSolicitante,
        IdentificacionSolicitante = request.IsProvided(nameof(request.IdentificacionSolicitante)) ? request.IdentificacionSolicitante : row.IdentificacionSolicitante,
    };

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static AppResponses<EditarExpedienteResponseDto> Fail(string code, string requestId, string? message = null) =>
        EditarExpedienteErrorResponseFactory.Build<EditarExpedienteResponseDto>(code, requestId, message);
}
