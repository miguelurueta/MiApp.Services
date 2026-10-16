using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.GestorDocumental.InstrumentosArchivisticos;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Expedientes;
using MiApp.Repository.Repositorio.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public interface IExpedienteCatalogService
{
    Task<AppResponses<IReadOnlyList<TipoExpedienteDto>>> ListExpedienteTypesAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<TipoUnidadDocumentalDto>>> ListDocumentUnitTypesAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<UnidadConservacionDto>>> ListConservationUnitTypesAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<FondoDto>>> ListFondosAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<CicloArchivoDto>>> ListCyclesAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<OrganigramaDto>>> ListOrganigramasAsync(string alias, string requestId);
    Task<AppResponses<IReadOnlyList<AreaOrganicaDto>>> ListAreasAsync(int organigramaId, string alias, string requestId);
}

public interface IExpedienteCreateModelService
{
    Task<AppResponses<ExpedienteCreateModelDto>> GetAsync(string alias, string requestId);
}

public interface IExpedienteCycleContextService
{
    Task<AppResponses<IReadOnlyList<CicloArchivoDto>>> ListForInstrumentsAsync(
        IReadOnlyList<InstrumentoArchivisticoDto> instruments,
        string alias,
        string requestId);
}

public sealed class ExpedienteCycleContextService(
    IInstrumentoArchivisticoCicloRepository cycles) : IExpedienteCycleContextService
{
    public async Task<AppResponses<IReadOnlyList<CicloArchivoDto>>> ListForInstrumentsAsync(
        IReadOnlyList<InstrumentoArchivisticoDto> instruments,
        string alias,
        string requestId)
    {
        try
        {
            var visible = instruments
                .OrderBy(x => x.IdInstrumento)
                .GroupBy(x => x.IdInstrumento)
                .Select(x => x.First())
                .ToList();

            if (visible.Any(x => x.IdInstrumento <= 0 || x.IdTipoInstrumento <= 0
                || string.IsNullOrWhiteSpace(x.TipoInstrumento)))
                return Responses.Fail<IReadOnlyList<CicloArchivoDto>>(
                    "ARCHIVE_CYCLE_CONTEXT_INVALID",
                    "No fue posible resolver el contexto de los ciclos de archivo.", requestId);

            var cyclesByType = new Dictionary<int, IReadOnlyList<InstrumentoArchivisticoCicloRow>>();
            foreach (var idTipoInstrumento in visible.Select(x => x.IdTipoInstrumento).Distinct().OrderBy(x => x))
            {
                var rows = (await cycles.ListCyclesAsync(idTipoInstrumento, alias))
                    .OrderBy(x => x.IdCiclo)
                    .GroupBy(x => x.IdCiclo)
                    .Select(x => x.First())
                    .ToList();
                if (rows.Any(x => x.IdCiclo <= 0 || string.IsNullOrWhiteSpace(x.NombreCiclo)))
                    return Responses.Fail<IReadOnlyList<CicloArchivoDto>>(
                        "ARCHIVE_CYCLE_CONTEXT_INVALID",
                        "No fue posible resolver el contexto de los ciclos de archivo.", requestId);
                cyclesByType[idTipoInstrumento] = rows;
            }

            var data = visible.SelectMany(instrument =>
                    cyclesByType.GetValueOrDefault(instrument.IdTipoInstrumento, [])
                        .Select(cycle => new CicloArchivoDto
                        {
                            IdCiclo = cycle.IdCiclo,
                            NombreCiclo = cycle.NombreCiclo!.Trim(),
                            IdInstrumento = instrument.IdInstrumento,
                            IdTipoInstrumento = instrument.IdTipoInstrumento,
                            TipoInstrumento = instrument.TipoInstrumento.Trim()
                        }))
                .OrderBy(x => x.IdInstrumento)
                .ThenBy(x => x.IdCiclo)
                .ToList();

            return Responses.Ok<IReadOnlyList<CicloArchivoDto>>(data, requestId);
        }
        catch
        {
            return Responses.Fail<IReadOnlyList<CicloArchivoDto>>(
                "ARCHIVE_CYCLE_CATALOG_FAILED",
                "No fue posible consultar los ciclos de archivo.", requestId);
        }
    }
}

public sealed class ExpedienteCatalogService(
    IExpedienteTypeCatalogRepository expedienteTypes,
    IArchivoCatalogRepository archivo,
    IOrganizationalStructureCatalogRepository structure,
    IInstrumentoArchivisticoScopePolicy scopePolicy) : IExpedienteCatalogService
{
    public Task<AppResponses<IReadOnlyList<TipoExpedienteDto>>> ListExpedienteTypesAsync(string alias, string requestId) =>
        Execute(async () => (IReadOnlyList<TipoExpedienteDto>)(await expedienteTypes.ListActiveAsync(alias))
            .Select(x => new TipoExpedienteDto { IdTipoExpediente = x.Id, Nombre = x.Name ?? string.Empty, RequiereUnidadConservacion = x.RequiresConservationUnit == 1, Activo = x.State == 1 }).ToList(),
            "EXPEDIENTE_TYPE_CATALOG_FAILED", requestId);

    public Task<AppResponses<IReadOnlyList<TipoUnidadDocumentalDto>>> ListDocumentUnitTypesAsync(string alias, string requestId) =>
        Execute(async () => (IReadOnlyList<TipoUnidadDocumentalDto>)(await archivo.ListDocumentUnitTypesAsync(alias))
            .Select(x => new TipoUnidadDocumentalDto { IdTipoUnidadDocumental = x.Id, Nombre = x.Name ?? string.Empty }).ToList(),
            "DOCUMENT_UNIT_TYPE_CATALOG_FAILED", requestId);

    public Task<AppResponses<IReadOnlyList<UnidadConservacionDto>>> ListConservationUnitTypesAsync(string alias, string requestId) =>
        Execute(async () => (IReadOnlyList<UnidadConservacionDto>)(await archivo.ListConservationUnitTypesAsync(alias))
            .Select(x => new UnidadConservacionDto { IdTipoUnidadConservacion = x.Id, Nombre = x.Name ?? string.Empty, Descripcion = x.Description, ActivoParaExpediente = x.ActiveForExpediente == 1 }).ToList(),
            "CONSERVATION_UNIT_TYPE_CATALOG_FAILED", requestId);

    public Task<AppResponses<IReadOnlyList<FondoDto>>> ListFondosAsync(string alias, string requestId) =>
        Execute(async () => (IReadOnlyList<FondoDto>)(await archivo.ListFondosAsync(alias))
            .Select(x => new FondoDto { IdFondo = x.Id, Nombre = x.Name ?? string.Empty, Activo = x.State == 1 }).ToList(),
            "FONDO_CATALOG_FAILED", requestId);

    public Task<AppResponses<IReadOnlyList<CicloArchivoDto>>> ListCyclesAsync(string alias, string requestId) =>
        Execute(async () => (IReadOnlyList<CicloArchivoDto>)(await archivo.ListCyclesAsync(alias))
            .Select(x => new CicloArchivoDto { IdCiclo = x.Id, NombreCiclo = x.Name ?? string.Empty }).ToList(),
            "ARCHIVE_CYCLE_CATALOG_FAILED", requestId);

    public async Task<AppResponses<IReadOnlyList<OrganigramaDto>>> ListOrganigramasAsync(string alias, string requestId)
    {
        try
        {
            var scope = await scopePolicy.ResolveAsync(alias);
            var rows = await structure.ListActiveOrganigramasAsync(alias);
            var visible = scope.EsGlobal ? rows : rows.Where(x => x.Id == scope.IdOrganigrama);
            return Responses.Ok<IReadOnlyList<OrganigramaDto>>(visible.Select(x => new OrganigramaDto
                { IdOrganigrama = x.Id, Nombre = x.Name ?? string.Empty, Activo = x.State == 1 }).ToList(), requestId);
        }
        catch (UnauthorizedAccessException) { return Responses.Fail<IReadOnlyList<OrganigramaDto>>("EXPEDIENTE_SCOPE_FORBIDDEN", "No fue posible resolver el alcance autorizado.", requestId); }
        catch { return Responses.Fail<IReadOnlyList<OrganigramaDto>>("ORGANIGRAMA_CATALOG_FAILED", "No fue posible consultar los organigramas.", requestId); }
    }

    public async Task<AppResponses<IReadOnlyList<AreaOrganicaDto>>> ListAreasAsync(int organigramaId, string alias, string requestId)
    {
        if (organigramaId <= 0) return Responses.Fail<IReadOnlyList<AreaOrganicaDto>>("ORGANIGRAMA_ID_INVALID", "El organigrama es requerido.", requestId);
        try
        {
            var scope = await scopePolicy.ResolveAsync(alias);
            if (!scope.EsGlobal && scope.IdOrganigrama != organigramaId)
                return Responses.Fail<IReadOnlyList<AreaOrganicaDto>>("EXPEDIENTE_SCOPE_FORBIDDEN", "El organigrama no pertenece al alcance autorizado.", requestId);
            var rows = await structure.ListActiveAreasAsync(organigramaId, scope.EsGlobal ? null : scope.AuthorizedAreaIds, alias);
            return Responses.Ok<IReadOnlyList<AreaOrganicaDto>>(rows.Select(x => new AreaOrganicaDto
                { IdArea = x.Id, IdOrganigrama = x.OrganigramaId, Codigo = x.Code, Nombre = x.Name ?? string.Empty, Activo = x.State == 1 }).ToList(), requestId);
        }
        catch (UnauthorizedAccessException) { return Responses.Fail<IReadOnlyList<AreaOrganicaDto>>("EXPEDIENTE_SCOPE_FORBIDDEN", "No fue posible resolver el alcance autorizado.", requestId); }
        catch { return Responses.Fail<IReadOnlyList<AreaOrganicaDto>>("AREA_CATALOG_FAILED", "No fue posible consultar las áreas.", requestId); }
    }

    private static async Task<AppResponses<T>> Execute<T>(Func<Task<T>> action, string code, string requestId)
    {
        try { return Responses.Ok(await action(), requestId); }
        catch { return Responses.Fail<T>(code, "No fue posible consultar el catálogo solicitado.", requestId); }
    }
}

public sealed class ExpedienteCreateModelService(
    IExpedienteCatalogService catalogs,
    IInstrumentoArchivisticoQueryService instruments,
    IExpedienteCycleContextService cycleContext,
    IInstrumentoArchivisticoScopePolicy scopePolicy,
    IInitialExpedienteContextResolver initialContextResolver,
    ICurrentUserService currentUser) : IExpedienteCreateModelService
{
    public async Task<AppResponses<ExpedienteCreateModelDto>> GetAsync(string alias, string requestId)
    {
        if (!currentUser.HasPermission(DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES))
            return Responses.Fail<ExpedienteCreateModelDto>("EXPEDIENTE_CREATE_FORBIDDEN", "No tiene permiso para registrar expedientes.", requestId);
        try
        {
            var scope = await scopePolicy.ResolveAsync(alias);
            var initialContext = await initialContextResolver.ResolveAsync(alias);
            var instrumentResult = initialContext is { IdOrganigrama: > 0, IdArea: > 0 }
                ? await instruments.ListForCreationAsync(initialContext.IdOrganigrama.Value,
                    initialContext.IdArea.Value, alias, requestId)
                : Responses.Ok<IReadOnlyList<InstrumentoArchivisticoDto>>([], requestId);
            var types = await catalogs.ListExpedienteTypesAsync(alias, requestId);
            var documentTypes = await catalogs.ListDocumentUnitTypesAsync(alias, requestId);
            var units = await catalogs.ListConservationUnitTypesAsync(alias, requestId);
            var fondos = await catalogs.ListFondosAsync(alias, requestId);
            var orgs = await catalogs.ListOrganigramasAsync(alias, requestId);
            var areas = initialContext.IdOrganigrama is > 0
                ? await catalogs.ListAreasAsync(initialContext.IdOrganigrama.Value, alias, requestId)
                : Responses.Ok<IReadOnlyList<AreaOrganicaDto>>([], requestId);
            var visibleInstruments = instrumentResult.data ?? Array.Empty<InstrumentoArchivisticoDto>();
            var cycles = instrumentResult.success
                ? await cycleContext.ListForInstrumentsAsync(visibleInstruments, alias, requestId)
                : Responses.Fail<IReadOnlyList<CicloArchivoDto>>(
                    "ARCHIVE_CYCLE_CATALOG_FAILED", "No fue posible consultar los ciclos de archivo.", requestId);
            if (!types.success || !documentTypes.success || !units.success || !fondos.success
                || !cycles.success || !orgs.success || !areas.success || !instrumentResult.success)
                return Responses.Fail<ExpedienteCreateModelDto>("EXPEDIENTE_CREATE_MODEL_FAILED", "No fue posible preparar el formulario de expediente.", requestId);
            var canGlobal = currentUser.HasPermission(DocuArchiPermissionsGD.GA_MANAGER_GESTION);
            var activeTypes = types.data.Where(x => x.Activo).OrderBy(x => x.IdTipoExpediente).ToList();
            var defaultType = Unique(activeTypes, x => x.IdTipoExpediente);
            var defaultDocumentType = documentTypes.data.OrderBy(x => x.IdTipoUnidadDocumental)
                .Select(x => (int?)x.IdTipoUnidadDocumental).FirstOrDefault();
            var defaultFondo = Unique(fondos.data.Where(x => x.Activo), x => x.IdFondo);
            var defaultInstrument = Unique(visibleInstruments.Where(x => x.Activo), x => x.IdInstrumento);
            var defaultCycle = defaultInstrument is > 0
                ? cycles.data.Where(x => x.IdInstrumento == defaultInstrument.Value)
                    .OrderBy(x => x.IdCiclo).Select(x => (int?)x.IdCiclo).FirstOrDefault()
                : null;
            var selectedType = defaultType is > 0
                ? activeTypes.First(x => x.IdTipoExpediente == defaultType.Value)
                : null;
            var defaultUnit = selectedType?.RequiereUnidadConservacion == true
                ? Unique(units.data.Where(x => x.ActivoParaExpediente), x => x.IdTipoUnidadConservacion)
                : null;
            return Responses.Ok(new ExpedienteCreateModelDto
            {
                Capabilities = new ExpedienteCapabilitiesDto { PuedeConsultar = true, PuedeRelacionar = true, PuedeCrear = true, PuedeEditar = currentUser.HasPermission(DocuArchiPermissionsGD.GA_EDITA_EXPEDIENTES), PuedeVerInstrumentosGlobales = canGlobal, ScopeInstrumentos = canGlobal ? "GLOBAL" : scope.ScopeEfectivo },
                TiposExpediente = types.data, TiposUnidadDocumental = documentTypes.data,
                UnidadesConservacion = units.data, Fondos = fondos.data, Ciclos = cycles.data,
                Organigramas = orgs.data, AreasIniciales = areas.data,
                InstrumentosIniciales = visibleInstruments,
                Defaults = new ExpedienteCreateDefaultsDto
                {
                    IdOrganigrama = initialContext.IdOrganigrama,
                    IdArea = initialContext.IdArea,
                    IdInstrumento = defaultInstrument,
                    IdCiclo = defaultCycle,
                    IdTipoExpediente = defaultType,
                    IdTipoUnidadDocumental = defaultDocumentType,
                    IdFondo = defaultFondo,
                    IdUnidadConservacion = defaultUnit,
                    FechaExtremaInicial = DateTime.UtcNow.Date
                }
            }, requestId);
        }
        catch (UnauthorizedAccessException) { return Responses.Fail<ExpedienteCreateModelDto>("EXPEDIENTE_SCOPE_FORBIDDEN", "No fue posible resolver el alcance autorizado.", requestId); }
        catch { return Responses.Fail<ExpedienteCreateModelDto>("EXPEDIENTE_CREATE_MODEL_FAILED", "No fue posible preparar el formulario de expediente.", requestId); }
    }

    private static int? Unique<T>(IEnumerable<T> source, Func<T, int> idSelector)
    {
        var ids = source.Select(idSelector).Where(x => x > 0).Distinct().Take(2).ToList();
        return ids.Count == 1 ? ids[0] : null;
    }
}

internal static class Responses
{
    public static AppResponses<T> Ok<T>(T data, string id) => new() { success = true, message = "OK", data = data, errors = [], meta = new AppMeta { Status = "success", RequestId = id } };
    public static AppResponses<T> Fail<T>(string code, string message, string id) => new() { success = false, message = code, errors = [new { Code = code, UserMessage = message, RequestId = id }], meta = new AppMeta { Status = "error", RequestId = id } };
}
