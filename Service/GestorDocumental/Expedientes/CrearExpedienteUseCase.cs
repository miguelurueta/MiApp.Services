using System.Diagnostics;
using System.Globalization;
using System.Xml;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public interface ICrearExpedienteUseCase
{
    Task<AppResponses<CrearExpedienteResponseDto>> ExecuteAsync(
        CrearExpedienteRequestDto request, string ipAddress, string requestId,
        CancellationToken cancellationToken = default);
}

public interface IExpedienteIndiceXmlInitializer
{
    Task<string> InitializeAsync(ExpedienteWriteResult result, ExpedienteCreateLookup lookup,
        CancellationToken cancellationToken);
    Task CompensateAsync(string path, CancellationToken cancellationToken);
}

public sealed class ExpedienteIndiceXmlInitializer : IExpedienteIndiceXmlInitializer
{
    public async Task<string> InitializeAsync(ExpedienteWriteResult result, ExpedienteCreateLookup lookup,
        CancellationToken cancellationToken)
    {
        var basePath = Path.GetFullPath(lookup.RutaBase.Trim().Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar));
        if (!Directory.Exists(basePath)) throw new ExpedienteWriteException("initialize-xml", "EXPEDIENTE_XML_BASE_PATH_NOT_FOUND");
        var diskPath = Path.Combine(basePath, result.Disco.ToString().PadLeft(9, '0'));
        Directory.CreateDirectory(diskPath);
        var finalPath = Path.GetFullPath(Path.Combine(diskPath, result.IdExpediente.ToString().PadLeft(9, '0') + ".xml"));
        if (!finalPath.StartsWith(diskPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new ExpedienteWriteException("initialize-xml", "EXPEDIENTE_XML_PATH_INVALID");
        if (File.Exists(finalPath)) throw new ExpedienteWriteException("initialize-xml", "EXPEDIENTE_XML_ALREADY_EXISTS");
        var tempPath = finalPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            var settings = new XmlWriterSettings
            {
                Async = true, Encoding = new System.Text.UTF8Encoding(false), Indent = true,
                OmitXmlDeclaration = false
            };
            await using (var stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough))
            using (var writer = XmlWriter.Create(stream, settings))
            {
                await writer.WriteStartDocumentAsync();
                await writer.WriteStartElementAsync(null, "tipoIndiceContenido", null);
                await writer.WriteElementStringAsync(null, "tipofechaIndiceElectronico", null,
                    DateTime.UtcNow.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                await writer.WriteElementStringAsync(null, "tipoExpedienteFoliado", null, lookup.TipoExpediente);
                await writer.WriteStartElementAsync(null, "detalleindice", null);
                await writer.WriteElementStringAsync(null, "identicacionexpediente", null, result.IdExpediente.ToString(CultureInfo.InvariantCulture));
                await writer.WriteElementStringAsync(null, "autorexpediente", null, lookup.Autor);
                await writer.WriteElementStringAsync(null, "entidadexpediente", null, lookup.Entidad);
                await writer.WriteEndElementAsync();
                await writer.WriteStartElementAsync(null, "tipodocumentoFoliado", "http://www.w3.org/2001/XMLSchema-instance");
                await writer.WriteEndElementAsync();
                await writer.WriteEndElementAsync();
                await writer.WriteEndDocumentAsync();
                await writer.FlushAsync();
                await stream.FlushAsync(cancellationToken);
            }
            File.Move(tempPath, finalPath);
            return finalPath;
        }
        catch (Exception ex)
        {
            var failure = PreserveInitializationFailure(ex, () => { if (File.Exists(tempPath)) File.Delete(tempPath); });
            if (ReferenceEquals(failure, ex)) throw;
            throw failure;
        }
    }

    // Narrow pure boundary: cleanup is supplied so principal/secondary preservation can be tested
    // without changing production ACLs or introducing a global filesystem abstraction.
    private static ExpedienteWriteException PreserveInitializationFailure(Exception principal, Action cleanup)
    {
        var failure = principal as ExpedienteWriteException ?? new ExpedienteWriteException("initialize-xml", "EXPEDIENTE_XML_FAILED", principal);
        try { cleanup(); }
        catch (Exception secondary)
        {
            return new ExpedienteWriteException("initialize-xml", failure.TechnicalCode, failure, compensationFailure: secondary);
        }
        return failure;
    }

    public Task CompensateAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }
}

public sealed class CrearExpedienteUseCase : ICrearExpedienteUseCase
{
    private readonly ICurrentUserService _currentUser;
    private readonly IInstrumentoArchivisticoScopePolicy _scopePolicy;
    private readonly IInstrumentoArchivisticoRetencionRepository _retention;
    private readonly IExpedienteWriteRepository _repository;
    private readonly IExpedienteIndiceXmlInitializer _xml;
    private readonly ILogger<CrearExpedienteUseCase> _logger;

    public CrearExpedienteUseCase(ICurrentUserService currentUser,
        IInstrumentoArchivisticoScopePolicy scopePolicy,
        IInstrumentoArchivisticoRetencionRepository retention,
        IExpedienteWriteRepository repository, IExpedienteIndiceXmlInitializer xml,
        ILogger<CrearExpedienteUseCase> logger)
    {
        _currentUser = currentUser; _scopePolicy = scopePolicy; _retention = retention;
        _repository = repository; _xml = xml; _logger = logger;
    }

    public async Task<AppResponses<CrearExpedienteResponseDto>> ExecuteAsync(
        CrearExpedienteRequestDto request, string ipAddress, string requestId,
        CancellationToken cancellationToken = default)
    {
        var timer = Stopwatch.StartNew();
        var stage = "authorize";
        var operation = "resolve-identity";
        int? userId = null;
        try
        {
            if (!_currentUser.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES))
                return Fail("EXPEDIENTE_CREATE_FORBIDDEN", "No tiene permiso para registrar expedientes.", requestId);
            userId = _currentUser.ResolveUsuarioIdOrThrow();
            var alias = _currentUser.ResolveAliasOrThrow();
            var login = _currentUser.ResolveLoginOrThrow();
            if (!int.TryParse(_currentUser.GetClaimValue(DocuArchiClaimTypes.empresaId), out var companyId) || companyId <= 0)
                return Fail("EXPEDIENTE_CONTEXT_INVALID", "No fue posible resolver el contexto autenticado.", requestId);
            var contractError = ValidateRequest(request);
            if (contractError is not null) return Fail(contractError.Value.Code, contractError.Value.Message, requestId);

            stage = "scope";
            operation = "resolve-scope";
            var scope = await _scopePolicy.ResolveAsync(alias);
            if (!scope.EsGlobal && (scope.IdOrganigrama != request.IdOrganigrama
                || scope.AuthorizedAreaIds?.Contains(request.IdArea) != true))
                return Fail("EXPEDIENTE_SCOPE_FORBIDDEN", "El organigrama o área no pertenece al alcance autorizado.", requestId);

            stage = "retention";
            operation = "read-instrument";
            var instrument = await _retention.GetInstrumentAsync(request.IdInstrumento, alias);
            if (instrument is null || instrument.EstadoInstrumento != 1)
                return Fail("EXPEDIENTE_INSTRUMENT_NOT_FOUND", "El instrumento no existe o no está activo.", requestId);
            operation = "read-retention";
            var configuration = request.IdSubSerie is > 0
                ? await _retention.GetSubSeriesRetentionAsync(request.IdSerie, request.IdSubSerie.Value, alias)
                : await _retention.GetSeriesRetentionAsync(request.IdInstrumento, request.IdSerie, alias);
            if (configuration is null)
                return Fail("EXPEDIENTE_CLASSIFICATION_INVALID", "La serie o subserie no pertenece a la clasificación solicitada.", requestId);
            MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos.InstrumentoArchivisticoRetencionDto calculated;
            try
            {
                operation = "calculate-retention";
                calculated = InstrumentoArchivisticoRetencionRules.Calculate(request.IdInstrumento,
                    instrument.IdTipoInstrumento, request.IdSerie, request.IdSubSerie,
                    request.FechaExtremaInicial.Date, configuration);
            }
            catch (ArgumentOutOfRangeException)
            {
                return Fail("EXPEDIENTE_DATES_INVALID", "La fecha excede el rango permitido al calcular la retención.", requestId);
            }
            if (calculated.Warnings.Count > 0)
                return Fail("EXPEDIENTE_RETENTION_NOT_CONFIGURED", "La serie o subserie no registra el tiempo de retención obligatorio.", requestId);

            stage = "lookup";
            operation = "resolve-lookup";
            var lookup = await _repository.ResolveLookupAsync(request.IdTipoExpediente,
                request.IdTipoUnidadDocumental, request.IdInstrumento, request.IdCiclo,
                request.IdFondo, request.IdOrganigrama, request.IdArea, request.IdSerie,
                request.IdSubSerie, request.IdUnidadConservacion,
                companyId, userId.Value, alias, cancellationToken);
            if (lookup is null)
                return Fail("EXPEDIENTE_REFERENCE_INVALID", "Una referencia no existe, está inactiva o es incompatible.", requestId);

            stage = "transaction";
            operation = "create-expediente";
            var command = new ExpedienteWriteCommand(userId.Value, companyId, login,
                string.IsNullOrWhiteSpace(ipAddress) ? "unknown" : ipAddress,
                (request.NombreExpediente ?? string.Empty).Trim(), Normalize(request.AliasExpediente),
                request.IdTipoExpediente, request.IdTipoUnidadDocumental, request.IdInstrumento,
                request.IdCiclo, request.IdFondo, request.IdOrganigrama, request.IdArea,
                request.IdSerie, request.IdSubSerie, request.FechaExtremaInicial.Date,
                request.FechaExtremaFinal?.Date, request.NumeroFolios ?? 0,
                Normalize(request.NombreResponsable), Normalize(request.IdentificacionResponsable),
                request.IdUnidadConservacion,
                calculated.FechaRetencionGestion, calculated.FechaRetencionCentral, lookup,
                request.TemaExpediente, request.AsuntoExpediente,
                request.ObservacionExpediente, Normalize(request.NombreSolicitante), Normalize(request.IdentificacionSolicitante));
            var written = await _repository.CreateAsync(command, alias,
                (result, ct) => _xml.InitializeAsync(result, lookup, ct),
                _xml.CompensateAsync, cancellationToken);
            var response = new CrearExpedienteResponseDto
            {
                IdExpediente = written.IdExpediente, CodigoUnico = written.CodigoUnico,
                CodigoCorto = written.CodigoCorto, Consecutivo = written.Consecutivo,
                AliasExpediente = command.AliasExpediente,
                FechaRetencionGestion = calculated.FechaRetencionGestion,
                FechaRetencionCentral = calculated.FechaRetencionCentral
            };
            _logger.LogInformation("Create expediente completed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} Operation {Operation} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
                requestId, userId, "completed", operation, timer.Elapsed.TotalMilliseconds, "NONE", "success");
            return new AppResponses<CrearExpedienteResponseDto> { success = true, message = "EXPEDIENTE_CREATED",
                data = response, errors = [], meta = new AppMeta { Status = "success", RequestId = requestId } };
        }
        catch (UnauthorizedAccessException) when (stage is "authorize" or "scope")
        {
            _logger.LogWarning("Create expediente denied RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} Operation {Operation} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
                requestId, userId, stage, operation, timer.Elapsed.TotalMilliseconds, "EXPEDIENTE_SCOPE_FORBIDDEN", "forbidden");
            return Fail("EXPEDIENTE_SCOPE_FORBIDDEN", "No fue posible validar el alcance autorizado.", requestId);
        }
        catch (Exception ex)
        {
            var diagnostic = CrearExpedienteDiagnostic.From(ex, stage, operation);
            _logger.LogError("Create expediente failed RequestId {RequestId} UsuarioId {UsuarioId} Stage {Stage} Operation {Operation} TechnicalCode {TechnicalCode} TechnicalDetail {TechnicalDetail} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} RollbackFailed {RollbackFailed} CompensationFailed {CompensationFailed} CleanupFailed {CleanupFailed}",
                requestId, userId, diagnostic.Stage, diagnostic.Operation, diagnostic.TechnicalCode,
                diagnostic.TechnicalDetail, timer.Elapsed.TotalMilliseconds, "EXPEDIENTE_CREATE_FAILED", "error",
                diagnostic.RollbackFailed, diagnostic.CompensationFailed, diagnostic.CleanupFailed);
            return CrearExpedienteErrorResponseFactory.Build("EXPEDIENTE_CREATE_FAILED", requestId,
                "No fue posible crear el expediente.", diagnostic);
        }
    }

    private static (string Code, string Message)? ValidateRequest(CrearExpedienteRequestDto request)
    {
        if ((request.NombreExpediente?.Length ?? 0) > 70)
            return ("EXPEDIENTE_NAME_INVALID", "El nombre del expediente admite máximo 70 caracteres; si se omite, se genera automáticamente.");
        if (request.AliasExpediente?.Trim().Length > 120)
            return ("EXPEDIENTE_ALIAS_INVALID", "El alias admite máximo 120 caracteres.");
        if (request.IdTipoExpediente <= 0 || request.IdTipoUnidadDocumental <= 0
            || request.IdInstrumento <= 0 || request.IdCiclo <= 0 || request.IdOrganigrama <= 0
            || request.IdArea <= 0 || request.IdSerie <= 0 || request.IdSubSerie is <= 0
            || request.IdFondo is <= 0 || request.IdUnidadConservacion is <= 0)
            return ("EXPEDIENTE_REQUEST_INVALID", "Los identificadores informados deben ser positivos.");
        if (request.NombreResponsable?.Trim().Length > 255
            || request.IdentificacionResponsable?.Trim().Length > 120)
            return ("EXPEDIENTE_RESPONSIBLE_INVALID", "Los datos textuales del responsable exceden la longitud permitida.");
        if (request.IdentificacionSolicitante?.Length > 60)
            return ("EXPEDIENTE_REQUEST_INVALID", "La identificación del solicitante admite máximo 60 caracteres.");
        if (request.FechaExtremaInicial.Year < 1000 || request.FechaExtremaFinal?.Year < 1000
            || request.FechaExtremaFinal < request.FechaExtremaInicial)
            return ("EXPEDIENTE_DATES_INVALID", "Las fechas extremas no son válidas.");
        if (request.NumeroFolios is < 0)
            return ("EXPEDIENTE_FOLIOS_INVALID", "El número de folios no puede ser negativo.");
        return null;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static AppResponses<CrearExpedienteResponseDto> Fail(string code, string message, string id) =>
        CrearExpedienteErrorResponseFactory.Build(code, id, message);
}
