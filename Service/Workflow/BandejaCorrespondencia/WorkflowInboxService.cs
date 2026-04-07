using ClosedXML.Excel;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Workflow.BandejaCorrespondencia;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.UI.MuiTable;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Text;

namespace MiApp.Services.Service.Workflow.BandejaCorrespondencia
{
    /// <summary>
    /// Ejecuta la consulta final de la bandeja workflow usando el contexto resuelto y la metadata dinamica.
    /// </summary>
    public interface IWorkflowInboxRepository
    {
        /// <summary>
        /// Consulta filas del inbox workflow para la bandeja de gestion.
        /// </summary>
        Task<AppResponses<WorkflowInboxRowsResultDto>> GetInboxAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);

        /// <summary>
        /// Consulta el total filtrado para exportacion sin materializar el dataset completo.
        /// </summary>
        Task<AppResponses<int>> GetInboxCountAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);

        /// <summary>
        /// Consulta todas las filas exportables reutilizando los filtros ya resueltos.
        /// </summary>
        Task<AppResponses<List<Dictionary<string, object?>>>> ExportInboxAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);

        /// <summary>
        /// Consulta sugerencias autocomplete del inbox workflow sin retornar filas completas.
        /// </summary>
        Task<AppResponses<WorkflowInboxAutocompleteResponseDto>> GetAutocompleteAsync(
            WorkflowInboxDynamicTableRequestDto request,
            string search,
            int limit,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);
    }

    public sealed class WorkflowInboxRowsResultDto
    {
        public List<Dictionary<string, object?>> Rows { get; set; } = [];
        public int TotalRecords { get; set; }
    }

    public sealed class WorkflowInboxCountRowDto
    {
        public int Total_Count { get; set; }
    }

    /// <summary>
    /// Servicio final que expone la bandeja workflow como DynamicUiTableDto.
    /// </summary>
    public interface IWorkflowInboxService
    {
        /// <summary>
        /// Resuelve contexto, metadata y datos de bandeja workflow para el usuario autenticado.
        /// </summary>
        Task<AppResponses<DynamicUiTableDto>> SolicitaBandejaWorkflowAsync(
            WorkflowInboxApiRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias);

        /// <summary>
        /// Exporta la bandeja workflow del usuario autenticado en el formato solicitado.
        /// </summary>
        Task<AppResponses<WorkflowInboxExportFileDto>> ExportBandejaWorkflowAsync(
            WorkflowInboxExportRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias);

        /// <summary>
        /// Resuelve sugerencias autocomplete para la bandeja workflow del usuario autenticado.
        /// </summary>
        Task<AppResponses<WorkflowInboxAutocompleteResponseDto>> AutocompleteBandejaWorkflowAsync(
            WorkflowInboxAutocompleteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    /// <summary>
    /// Adaptador final hacia Dapper para el inbox workflow.
    /// </summary>
    public sealed class WorkflowInboxRepository : IWorkflowInboxRepository
    {
        private readonly IDapperCrudEngine _dapperCrudEngine;
        private readonly IWorkflowInboxQueryBuilder _queryBuilder;

        public WorkflowInboxRepository(
            IDapperCrudEngine dapperCrudEngine,
            IWorkflowInboxQueryBuilder queryBuilder)
        {
            _dapperCrudEngine = dapperCrudEngine;
            _queryBuilder = queryBuilder;
        }

        /// <inheritdoc />
        public async Task<AppResponses<WorkflowInboxRowsResultDto>> GetInboxAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            if (context == null)
            {
                return Validation("context", "Context requerido");
            }

            if (dynamicColumns == null)
            {
                return Validation("dynamicColumns", "DynamicColumns requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return Validation("defaultDbAliasWorkflow", "DefaultDbAliasWorkflow requerido");
            }

            try
            {
                var queryOptions = _queryBuilder.Build(
                    request,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow);
                var countQueryOptions = _queryBuilder.BuildCount(
                    request,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow);

                var result = await _dapperCrudEngine.GetAllAsync<object>(queryOptions);
                if (result == null || !result.Success)
                {
                    return new AppResponses<WorkflowInboxRowsResultDto>
                    {
                        success = false,
                        message = "Error consultando bandeja workflow",
                        data = null!,
                        errors =
                        [
                            new AppError
                            {
                                Field = "GetInboxAsync",
                                Message = result?.Message ?? "Sin respuesta del motor de datos",
                                Type = "Repository"
                            }
                        ]
                    };
                }

                var countResult = await _dapperCrudEngine.GetAllAsync<WorkflowInboxCountRowDto>(countQueryOptions);
                if (countResult == null || !countResult.Success)
                {
                    return new AppResponses<WorkflowInboxRowsResultDto>
                    {
                        success = false,
                        message = "Error consultando total de bandeja workflow",
                        data = null!,
                        errors =
                        [
                            new AppError
                            {
                                Field = "GetInboxAsync",
                                Message = countResult?.Message ?? "Sin respuesta del motor de datos para el total",
                                Type = "Repository"
                            }
                        ]
                    };
                }

                var rows = NormalizeRows(result.Data);
                var totalRecords = countResult.Data.FirstOrDefault()?.Total_Count ?? 0;
                return new AppResponses<WorkflowInboxRowsResultDto>
                {
                    success = true,
                    message = rows.Count == 0 ? "Sin resultados" : "OK",
                    data = new WorkflowInboxRowsResultDto
                    {
                        Rows = rows,
                        TotalRecords = totalRecords
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<WorkflowInboxRowsResultDto>
                {
                    success = false,
                    message = "Error consultando bandeja workflow",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Field = "GetInboxAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<int>> GetInboxCountAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            if (request == null)
            {
                return ValidationCount("request", "Request requerido");
            }

            if (context == null)
            {
                return ValidationCount("context", "Context requerido");
            }

            if (dynamicColumns == null)
            {
                return ValidationCount("dynamicColumns", "DynamicColumns requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return ValidationCount("defaultDbAliasWorkflow", "DefaultDbAliasWorkflow requerido");
            }

            try
            {
                var countQueryOptions = _queryBuilder.BuildCount(
                    request,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow);

                var countResult = await _dapperCrudEngine.GetAllAsync<WorkflowInboxCountRowDto>(countQueryOptions);
                if (countResult == null || !countResult.Success)
                {
                    return new AppResponses<int>
                    {
                        success = false,
                        message = "Error consultando total de bandeja workflow",
                        data = 0,
                        errors =
                        [
                            new AppError
                            {
                                Field = "GetInboxCountAsync",
                                Message = countResult?.Message ?? "Sin respuesta del motor de datos para el total",
                                Type = "Repository"
                            }
                        ]
                    };
                }

                return new AppResponses<int>
                {
                    success = true,
                    message = "OK",
                    data = countResult.Data.FirstOrDefault()?.Total_Count ?? 0,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<int>
                {
                    success = false,
                    message = "Error consultando total de bandeja workflow",
                    data = 0,
                    errors =
                    [
                        new AppError
                        {
                            Field = "GetInboxCountAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<List<Dictionary<string, object?>>>> ExportInboxAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            if (request == null)
            {
                return ValidationExport("request", "Request requerido");
            }

            if (context == null)
            {
                return ValidationExport("context", "Context requerido");
            }

            if (dynamicColumns == null)
            {
                return ValidationExport("dynamicColumns", "DynamicColumns requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return ValidationExport("defaultDbAliasWorkflow", "DefaultDbAliasWorkflow requerido");
            }

            try
            {
                var queryOptions = _queryBuilder.BuildExport(
                    request,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow);

                var result = await _dapperCrudEngine.GetAllAsync<object>(queryOptions);
                if (result == null || !result.Success)
                {
                    return new AppResponses<List<Dictionary<string, object?>>>
                    {
                        success = false,
                        message = "Error exportando bandeja workflow",
                        data = [],
                        errors =
                        [
                            new AppError
                            {
                                Field = "ExportInboxAsync",
                                Message = result?.Message ?? "Sin respuesta del motor de datos",
                                Type = "Repository"
                            }
                        ]
                    };
                }

                return new AppResponses<List<Dictionary<string, object?>>>
                {
                    success = true,
                    message = result.Data.Any() ? "OK" : "Sin resultados",
                    data = NormalizeRows(result.Data),
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<Dictionary<string, object?>>>
                {
                    success = false,
                    message = "Error exportando bandeja workflow",
                    data = [],
                    errors =
                    [
                        new AppError
                        {
                            Field = "ExportInboxAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<WorkflowInboxAutocompleteResponseDto>> GetAutocompleteAsync(
            WorkflowInboxDynamicTableRequestDto request,
            string search,
            int limit,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            if (request == null)
            {
                return ValidationAutocomplete("request", "Request requerido");
            }

            if (context == null)
            {
                return ValidationAutocomplete("context", "Context requerido");
            }

            if (dynamicColumns == null)
            {
                return ValidationAutocomplete("dynamicColumns", "DynamicColumns requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return ValidationAutocomplete("defaultDbAliasWorkflow", "DefaultDbAliasWorkflow requerido");
            }

            try
            {
                var queries = _queryBuilder.BuildAutocomplete(
                    search,
                    limit,
                    request,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow);

                var items = new List<WorkflowInboxAutocompleteItemDto>();
                foreach (var queryOptions in queries)
                {
                    if (items.Count >= limit)
                    {
                        break;
                    }

                    queryOptions.Limit = Math.Max(1, limit - items.Count);
                    var result = await _dapperCrudEngine.GetAllAsync<WorkflowInboxAutocompleteItemDto>(queryOptions);
                    if (result == null || !result.Success)
                    {
                        return new AppResponses<WorkflowInboxAutocompleteResponseDto>
                        {
                            success = false,
                            message = "Error consultando autocomplete workflow",
                            data = null!,
                            errors =
                            [
                                new AppError
                                {
                                    Field = "GetAutocompleteAsync",
                                    Message = result?.Message ?? "Sin respuesta del motor de datos",
                                    Type = "Repository"
                                }
                            ]
                        };
                    }

                    items.AddRange(result.Data);
                    items = NormalizeAutocompleteItems(items, limit);
                }

                return new AppResponses<WorkflowInboxAutocompleteResponseDto>
                {
                    success = true,
                    message = items.Count == 0 ? "Sin resultados" : "OK",
                    data = new WorkflowInboxAutocompleteResponseDto { Items = items },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<WorkflowInboxAutocompleteResponseDto>
                {
                    success = false,
                    message = "Error consultando autocomplete workflow",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Field = "GetAutocompleteAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        private static List<Dictionary<string, object?>> NormalizeRows(IEnumerable<object>? rows)
        {
            return rows?
                .Select(NormalizeRow)
                .ToList() ?? [];
        }

        private static Dictionary<string, object?> NormalizeRow(object row)
        {
            var normalized = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (row is IDictionary<string, object> values)
            {
                foreach (var pair in values)
                {
                    var key = pair.Key?.Trim();
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    normalized[key] = pair.Value;
                }
            }
            else if (row is IDictionary<string, object?> nullableValues)
            {
                foreach (var pair in nullableValues)
                {
                    var key = pair.Key?.Trim();
                    if (string.IsNullOrWhiteSpace(key))
                    {
                        continue;
                    }

                    normalized[key] = pair.Value;
                }
            }

            if (!normalized.ContainsKey("id") && normalized.TryGetValue("id_tarea", out var idTarea))
            {
                normalized["id"] = idTarea;
            }

            return normalized;
        }

        private static AppResponses<WorkflowInboxRowsResultDto> Validation(string field, string message) => new()
        {
            success = false,
            message = message,
            data = null!,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static AppResponses<int> ValidationCount(string field, string message) => new()
        {
            success = false,
            message = message,
            data = 0,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static AppResponses<List<Dictionary<string, object?>>> ValidationExport(string field, string message) => new()
        {
            success = false,
            message = message,
            data = [],
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static List<WorkflowInboxAutocompleteItemDto> NormalizeAutocompleteItems(
            IEnumerable<WorkflowInboxAutocompleteItemDto> items,
            int limit)
        {
            return items
                .Where(item => !string.IsNullOrWhiteSpace(item.Value) && !string.IsNullOrWhiteSpace(item.Field))
                .GroupBy(item => new { Value = item.Value.Trim(), Field = item.Field!.Trim() })
                .Select(group =>
                {
                    var item = group.First();
                    var value = item.Value.Trim();
                    return new WorkflowInboxAutocompleteItemDto
                    {
                        Value = value,
                        Label = string.IsNullOrWhiteSpace(item.Label) ? value : item.Label.Trim(),
                        Field = item.Field!.Trim()
                    };
                })
                .Take(limit)
                .ToList();
        }

        private static AppResponses<WorkflowInboxAutocompleteResponseDto> ValidationAutocomplete(string field, string message) => new()
        {
            success = false,
            message = message,
            data = null!,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };
    }

    /// <summary>
    /// Orquesta el flujo final de la bandeja workflow dinámica.
    /// </summary>
    public sealed class WorkflowInboxService : IWorkflowInboxService
    {
        private const string TableId = "workflowInboxgestion";
        private const int ExportMaxRows = 50000;
        private readonly IWorkflowInboxContextResolverService _contextResolverService;
        private readonly IWorkflowRouteColumnConfigRepository _routeColumnConfigRepository;
        private readonly IWorkflowInboxRepository _workflowInboxRepository;
        private readonly IWorkflowDynamicUiColumnBuilder _workflowDynamicUiColumnBuilder;
        private readonly IDynamicUiTableBuilder _dynamicUiTableBuilder;
        private readonly ICurrentUserService _currentUserService;

        public WorkflowInboxService(
            IWorkflowInboxContextResolverService contextResolverService,
            IWorkflowRouteColumnConfigRepository routeColumnConfigRepository,
            IWorkflowInboxRepository workflowInboxRepository,
            IWorkflowDynamicUiColumnBuilder workflowDynamicUiColumnBuilder,
            IDynamicUiTableBuilder dynamicUiTableBuilder,
            ICurrentUserService currentUserService)
        {
            _contextResolverService = contextResolverService;
            _routeColumnConfigRepository = routeColumnConfigRepository;
            _workflowInboxRepository = workflowInboxRepository;
            _workflowDynamicUiColumnBuilder = workflowDynamicUiColumnBuilder;
            _dynamicUiTableBuilder = dynamicUiTableBuilder;
            _currentUserService = currentUserService;
        }

        /// <inheritdoc />
        public async Task<AppResponses<DynamicUiTableDto>> SolicitaBandejaWorkflowAsync(
            WorkflowInboxApiRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (request == null)
            {
                return Validation("request", "Request requerido");
            }

            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return Validation(
                    "defaulaliaswf",
                    "Claim defaulaliaswf requerido para consultar bandeja workflow");
            }

            try
            {
                var contextResult = await _contextResolverService.ResolveAsync(idUsuarioGestion);
                if (!contextResult.success || contextResult.data == null)
                {
                    return FromFailure(contextResult, "No fue posible resolver el contexto workflow.");
                }

                var context = contextResult.data;
                var internalRequest = BuildInternalRequest(request, context, idUsuarioGestion, defaultDbAlias);

                var metadataResult = await _routeColumnConfigRepository.GetColumnsByRouteAsync(
                    new WorkflowRouteColumnConfigRequestDto
                    {
                        IdRutaWorkflow = context.IdRutaWorkflow,
                        DefaultDbAlias = defaultDbAliasWorkflow.Trim(),
                        Mode = internalRequest.ColumnMode
                    });

                if (!metadataResult.success || metadataResult.data == null)
                {
                    return FromFailure(metadataResult, "No fue posible resolver la metadata workflow.");
                }

                var dynamicColumns = metadataResult.data.Columns ?? [];
                var inboxResult = await _workflowInboxRepository.GetInboxAsync(
                    internalRequest,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow.Trim());

                if (!inboxResult.success)
                {
                    return FromFailure(inboxResult, "No fue posible consultar la bandeja workflow.");
                }

                var uiColumns = _workflowDynamicUiColumnBuilder.Build(dynamicColumns);
                var cellActions = BuildCellActions();
                var menuActions = BuildMenuActions();
                ValidateMenuContract(cellActions, menuActions);
                var rows = inboxResult.data?.Rows ?? [];
                var normalizedPage = NormalizePage(internalRequest.Page);
                var effectivePageSize = ResolveEffectivePageSize(internalRequest.PageSize, context.NumeroTareaLista);

                var table = await _dynamicUiTableBuilder.BuildAsync(new DynamicUiTableBuildInput
                {
                    Request = new DynamicUiTableQueryRequestDto
                    {
                        TableId = internalRequest.TableId,
                        DefaultDbAlias = defaultDbAlias,
                        Page = normalizedPage,
                        PageSize = effectivePageSize,
                        SortField = internalRequest.SortField,
                        SortDir = internalRequest.SortDir,
                        Search = internalRequest.Search,
                        IncludeConfig = true,
                        UseColumnConfigFromDb = false,
                        UserClaims = _currentUserService.Permisos
                    },
                    Rows = rows.Select(ToUiRowPayload).Cast<object>().ToList(),
                    Total = inboxResult.data?.TotalRecords ?? rows.Count,
                    Actions = [],
                    CellActions = cellActions,
                    Columns = uiColumns,
                    MenuActions = menuActions
                });

                return new AppResponses<DynamicUiTableDto>
                {
                    success = true,
                    message = rows.Count == 0 ? "Sin resultados" : "OK",
                    data = table,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<DynamicUiTableDto>
                {
                    success = false,
                    message = "Error consultando bandeja workflow",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Field = "SolicitaBandejaWorkflowAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<WorkflowInboxExportFileDto>> ExportBandejaWorkflowAsync(
            WorkflowInboxExportRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (request == null)
            {
                return ValidationExportFile("request", "Request requerido");
            }

            if (idUsuarioGestion <= 0)
            {
                return ValidationExportFile("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ValidationExportFile("defaultDbAlias", "DefaultDbAlias requerido");
            }

            var normalizedFormat = NormalizeExportFormat(request.Format);
            if (normalizedFormat == null)
            {
                return ValidationExportFile("format", "Formato de exportacion no soportado");
            }

            var normalizedExportMode = NormalizeExportMode(request.ExportMode);
            if (normalizedExportMode == null)
            {
                return ValidationExportFile("exportMode", "Modo de exportacion no soportado");
            }

            var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return ValidationExportFile(
                    "defaulaliaswf",
                    "Claim defaulaliaswf requerido para exportar bandeja workflow");
            }

            try
            {
                var contextResult = await _contextResolverService.ResolveAsync(idUsuarioGestion);
                if (!contextResult.success || contextResult.data == null)
                {
                    return FromExportFailure(contextResult, "No fue posible resolver el contexto workflow.");
                }

                var context = contextResult.data;
                var internalRequest = BuildInternalExportRequest(request, context, idUsuarioGestion, defaultDbAlias);

                var metadataResult = await _routeColumnConfigRepository.GetColumnsByRouteAsync(
                    new WorkflowRouteColumnConfigRequestDto
                    {
                        IdRutaWorkflow = context.IdRutaWorkflow,
                        DefaultDbAlias = defaultDbAliasWorkflow.Trim(),
                        Mode = internalRequest.ColumnMode
                    });

                if (!metadataResult.success || metadataResult.data == null)
                {
                    return FromExportFailure(metadataResult, "No fue posible resolver la metadata workflow.");
                }

                var dynamicColumns = metadataResult.data.Columns ?? [];
                var totalRecords = 0;
                if (string.Equals(normalizedExportMode, WorkflowInboxExportModes.AllMatching, StringComparison.OrdinalIgnoreCase))
                {
                    var totalResult = await _workflowInboxRepository.GetInboxCountAsync(
                        internalRequest,
                        context,
                        dynamicColumns,
                        defaultDbAliasWorkflow.Trim());

                    if (!totalResult.success)
                    {
                        return FromExportFailure(totalResult, "No fue posible calcular el total exportable.");
                    }

                    if (totalResult.data > ExportMaxRows)
                    {
                        return new AppResponses<WorkflowInboxExportFileDto>
                        {
                            success = false,
                            message = $"La exportacion supera el limite permitido de {ExportMaxRows} registros.",
                            data = null!,
                            errors =
                            [
                                new AppError
                                {
                                    Field = "exportLimit",
                                    Message = $"Total filtrado {totalResult.data} excede el limite de {ExportMaxRows}.",
                                    Type = "Functional"
                                }
                            ]
                        };
                    }

                    totalRecords = totalResult.data;
                }

                var exportResult = await _workflowInboxRepository.ExportInboxAsync(
                    internalRequest,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow.Trim());

                if (!exportResult.success)
                {
                    return FromExportFailure(exportResult, "No fue posible exportar la bandeja workflow.");
                }

                if (string.Equals(normalizedExportMode, WorkflowInboxExportModes.CurrentPage, StringComparison.OrdinalIgnoreCase))
                {
                    totalRecords = exportResult.data?.Count ?? 0;
                }

                var headerKeys = BuildExportHeaderKeys(dynamicColumns);
                var file = WorkflowInboxExportDocumentBuilder.Build(
                    new WorkflowInboxExportDocumentContext
                    {
                        Format = normalizedFormat,
                        ReportTitle = request.ReportTitle,
                        HeaderKeys = headerKeys,
                        Rows = exportResult.data ?? [],
                        TotalRecords = totalRecords,
                        GeneratedAtUtc = DateTime.UtcNow,
                        RequestedByUserId = idUsuarioGestion,
                        Request = request
                    });

                return new AppResponses<WorkflowInboxExportFileDto>
                {
                    success = true,
                    message = exportResult.data?.Count > 0 ? "OK" : "Sin resultados",
                    data = file,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<WorkflowInboxExportFileDto>
                {
                    success = false,
                    message = "Error exportando bandeja workflow",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Field = "ExportBandejaWorkflowAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        public async Task<AppResponses<WorkflowInboxAutocompleteResponseDto>> AutocompleteBandejaWorkflowAsync(
            WorkflowInboxAutocompleteRequestDto request,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (request == null)
            {
                return ValidationAutocompleteResponse("request", "Request requerido");
            }

            if (idUsuarioGestion <= 0)
            {
                return ValidationAutocompleteResponse("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return ValidationAutocompleteResponse("defaultDbAlias", "DefaultDbAlias requerido");
            }

            var policy = new WorkflowInboxQueryPolicy();
            var normalizedSearch = policy.NormalizeAutocompleteSearchTerm(request.Search);
            if (normalizedSearch == null)
            {
                return EmptyAutocomplete();
            }

            var limit = NormalizeAutocompleteLimit(request.Limit);
            var defaultDbAliasWorkflow = _currentUserService.GetClaimValue("defaulaliaswf");
            if (string.IsNullOrWhiteSpace(defaultDbAliasWorkflow))
            {
                return ValidationAutocompleteResponse(
                    "defaulaliaswf",
                    "Claim defaulaliaswf requerido para autocomplete workflow");
            }

            try
            {
                var contextResult = await _contextResolverService.ResolveAsync(idUsuarioGestion);
                if (!contextResult.success || contextResult.data == null)
                {
                    return FromAutocompleteFailure(contextResult, "No fue posible resolver el contexto workflow.");
                }

                var context = contextResult.data;
                var internalRequest = BuildInternalAutocompleteRequest(context, idUsuarioGestion, defaultDbAlias);
                var metadataResult = await _routeColumnConfigRepository.GetColumnsByRouteAsync(
                    new WorkflowRouteColumnConfigRequestDto
                    {
                        IdRutaWorkflow = context.IdRutaWorkflow,
                        DefaultDbAlias = defaultDbAliasWorkflow.Trim(),
                        Mode = internalRequest.ColumnMode
                    });

                if (!metadataResult.success || metadataResult.data == null)
                {
                    return FromAutocompleteFailure(metadataResult, "No fue posible resolver la metadata workflow.");
                }

                var dynamicColumns = metadataResult.data.Columns ?? [];
                var eligibleColumns = dynamicColumns
                    .Where(column => column.IsVisible && column.IsFilterable && policy.IsTextDataType(column.DataType) && policy.IsSelectableColumn(column))
                    .ToList();

                if (eligibleColumns.Count == 0)
                {
                    return EmptyAutocomplete();
                }

                var autocompleteResult = await _workflowInboxRepository.GetAutocompleteAsync(
                    internalRequest,
                    normalizedSearch,
                    limit,
                    context,
                    eligibleColumns,
                    defaultDbAliasWorkflow.Trim());

                if (!autocompleteResult.success)
                {
                    return FromAutocompleteFailure(autocompleteResult, "No fue posible consultar autocomplete workflow.");
                }

                return autocompleteResult;
            }
            catch (Exception ex)
            {
                return new AppResponses<WorkflowInboxAutocompleteResponseDto>
                {
                    success = false,
                    message = "Error consultando autocomplete workflow",
                    data = null!,
                    errors =
                    [
                        new AppError
                        {
                            Field = "AutocompleteBandejaWorkflowAsync",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ]
                };
            }
        }

        private static WorkflowInboxDynamicTableRequestDto BuildInternalRequest(
            WorkflowInboxApiRequestDto request,
            WorkflowInboxResolvedContextDto context,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            return new WorkflowInboxDynamicTableRequestDto
            {
                TableId = TableId,
                IdUsuarioGestion = idUsuarioGestion,
                IdRutaWorkflow = context.IdRutaWorkflow,
                NombreRuta = context.NombreRuta,
                DefaultDbAlias = defaultDbAlias.Trim(),
                IdActividad = context.IdActividad,
                IdUsuarioWorkflow = context.IdUsuarioWorkflow,
                ColumnMode = request.ColumnMode,
                EstadoTramite = request.EstadoTramite,
                TipoConsulta = NormalizeSearchType(request.SearchType),
                Search = request.Search,
                SortField = request.SortField,
                SortDir = request.SortDir,
                Page = request.Page,
                PageSize = request.PageSize,
                StructuredFilters = request.StructuredFilters ?? []
            };
        }

        private static WorkflowInboxDynamicTableRequestDto BuildInternalExportRequest(
            WorkflowInboxExportRequestDto request,
            WorkflowInboxResolvedContextDto context,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            return new WorkflowInboxDynamicTableRequestDto
            {
                TableId = TableId,
                IdUsuarioGestion = idUsuarioGestion,
                IdRutaWorkflow = context.IdRutaWorkflow,
                NombreRuta = context.NombreRuta,
                DefaultDbAlias = defaultDbAlias.Trim(),
                IdActividad = context.IdActividad,
                IdUsuarioWorkflow = context.IdUsuarioWorkflow,
                ColumnMode = request.ColumnMode,
                EstadoTramite = request.EstadoTramite,
                TipoConsulta = NormalizeSearchType(request.SearchType),
                Search = request.Search,
                SortField = request.SortField,
                SortDir = request.SortDir,
                Page = request.Page,
                PageSize = request.PageSize,
                ExportMode = NormalizeExportMode(request.ExportMode) ?? WorkflowInboxExportModes.AllMatching,
                StructuredFilters = request.StructuredFilters ?? []
            };
        }

        private static WorkflowInboxDynamicTableRequestDto BuildInternalAutocompleteRequest(
            WorkflowInboxResolvedContextDto context,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            return new WorkflowInboxDynamicTableRequestDto
            {
                TableId = TableId,
                IdUsuarioGestion = idUsuarioGestion,
                IdRutaWorkflow = context.IdRutaWorkflow,
                NombreRuta = context.NombreRuta,
                DefaultDbAlias = defaultDbAlias.Trim(),
                IdActividad = context.IdActividad,
                IdUsuarioWorkflow = context.IdUsuarioWorkflow,
                ColumnMode = WorkflowColumnListMode.ListaGestionTramite,
                EstadoTramite = "Todos",
                TipoConsulta = 1,
                Search = string.Empty,
                SortDir = "ASC",
                Page = 1,
                PageSize = WorkflowInboxQueryPolicy.AutocompleteDefaultLimit,
                StructuredFilters = []
            };
        }

        private static int NormalizeAutocompleteLimit(int? limit)
        {
            if (limit is null or <= 0)
            {
                return WorkflowInboxQueryPolicy.AutocompleteDefaultLimit;
            }

            return Math.Min(limit.Value, WorkflowInboxQueryPolicy.AutocompleteMaxLimit);
        }

        private static AppResponses<WorkflowInboxAutocompleteResponseDto> EmptyAutocomplete() => new()
        {
            success = true,
            message = "Sin resultados",
            data = new WorkflowInboxAutocompleteResponseDto { Items = [] },
            errors = []
        };

        private static int NormalizeSearchType(int searchType)
        {
            return searchType is 1 or 2 or 3
                ? searchType
                : 1;
        }

        private static Dictionary<string, object?> ToUiRowPayload(Dictionary<string, object?> row)
        {
            return new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase);
        }

        private static int NormalizePage(int page) => page <= 0 ? 1 : page;

        private static int ResolveEffectivePageSize(int requestedPageSize, int? numeroTareaLista)
        {
            if (numeroTareaLista is > 0)
            {
                return numeroTareaLista.Value;
            }

            return requestedPageSize <= 0 ? 1000 : requestedPageSize;
        }

        private static List<UiCellActionDto> BuildCellActions() =>
        [
            new UiCellActionDto
            {
                ColumnKey = "acciones",
                Action = new UiActionDto
                {
                    ActionId = "gestionar_tramite",
                    Label = "Gestionar trámite",
                    Placement = "row",
                    Presentation = "icon_button",
                    Behavior = "client_event",
                    Icon = "gestionar_tramite",
                    Tone = "primary",
                    Request = new DynamicUiActionRequestDto
                    {
                        RowIdField = "id_tarea",
                        PayloadFields = new Dictionary<string, string>
                        {
                            ["id_tarea"] = "id_tarea"
                        }
                    },
                    BehaviorConfig = new Dictionary<string, object?>
                    {
                        ["menuItems"] = new[]
                        {
                            "gestionar_tramite",
                            "reasignar_tramite",
                            "acciones_avanzadas"
                        }
                    }
                }
            }
        ];

        private static List<UiActionDto> BuildMenuActions() =>
        [
            new UiActionDto
            {
                ActionId = "gestionar_tramite",
                Label = "Gestionar trámite",
                Placement = "row",
                Presentation = "menu_item",
                Behavior = "client_event",
                Icon = "gestionar_tramite",
                Tone = "primary",
                Request = new DynamicUiActionRequestDto
                {
                    RowIdField = "id_tarea",
                    PayloadFields = new Dictionary<string, string>
                    {
                        ["id_tarea"] = "id_tarea"
                    }
                }
            },
            new UiActionDto
            {
                ActionId = "reasignar_tramite",
                Label = "Reasignar trámite",
                Placement = "row",
                Presentation = "menu_item",
                Behavior = "client_event",
                Icon = "reasignar_tramite",
                Request = new DynamicUiActionRequestDto
                {
                    RowIdField = "id_tarea",
                    PayloadFields = new Dictionary<string, string>
                    {
                        ["id_tarea"] = "id_tarea"
                    }
                }
            },
            new UiActionDto
            {
                ActionId = "acciones_avanzadas",
                Label = "Acciones avanzadas",
                Placement = "row",
                Presentation = "menu_item",
                Behavior = "menu_group",
                Children =
                [
                    new UiActionDto
                    {
                        ActionId = "redireccionar_externo",
                        Label = "Redireccionar externo",
                        Placement = "row",
                        Presentation = "menu_item",
                        Behavior = "client_event",
                        Request = new DynamicUiActionRequestDto
                        {
                            RowIdField = "id_tarea",
                            PayloadFields = new Dictionary<string, string>
                            {
                                ["id_tarea"] = "id_tarea"
                            }
                        }
                    },
                    new UiActionDto
                    {
                        IsDivider = true,
                        Behavior = string.Empty
                    },
                    new UiActionDto
                    {
                        ActionId = "archivar_tramite",
                        Label = "Archivar trámite",
                        Placement = "row",
                        Presentation = "menu_item",
                        Behavior = "client_event",
                        Tone = "danger",
                        Request = new DynamicUiActionRequestDto
                        {
                            RowIdField = "id_tarea",
                            PayloadFields = new Dictionary<string, string>
                            {
                                ["id_tarea"] = "id_tarea"
                            }
                        }
                    }
                ]
            }
        ];

        private static void ValidateMenuContract(
            IReadOnlyCollection<UiCellActionDto> cellActions,
            IReadOnlyCollection<UiActionDto> menuActions)
        {
            var menuCatalog = FlattenMenuActions(menuActions);
            var executableIds = menuCatalog
                .Where(action => !action.IsDivider)
                .Select(action => action.ActionId)
                .Where(actionId => !string.IsNullOrWhiteSpace(actionId))
                .ToList();

            var duplicateActionId = executableIds
                .GroupBy(actionId => actionId, StringComparer.Ordinal)
                .FirstOrDefault(group => group.Count() > 1);

            if (duplicateActionId != null)
            {
                throw new InvalidOperationException($"ActionId duplicado en MenuActions: {duplicateActionId.Key}");
            }

            foreach (var action in menuCatalog)
            {
                if (action.IsDivider)
                {
                    if (!string.IsNullOrWhiteSpace(action.ActionId) ||
                        !string.IsNullOrWhiteSpace(action.Behavior) ||
                        action.Request != null ||
                        action.Children?.Count > 0)
                    {
                        throw new InvalidOperationException("Los divisores de MenuActions no pueden tener ActionId, Behavior, Request ni Children.");
                    }

                    continue;
                }

                if (string.IsNullOrWhiteSpace(action.ActionId))
                {
                    throw new InvalidOperationException("Toda accion ejecutable o de submenu debe tener ActionId.");
                }
            }

            foreach (var cellAction in cellActions)
            {
                if (cellAction.Action?.BehaviorConfig == null ||
                    !cellAction.Action.BehaviorConfig.TryGetValue("menuItems", out var menuItemsValue) ||
                    menuItemsValue == null)
                {
                    continue;
                }

                var menuItems = ToMenuItemIds(menuItemsValue);
                foreach (var menuItem in menuItems)
                {
                    if (!executableIds.Contains(menuItem, StringComparer.Ordinal))
                    {
                        throw new InvalidOperationException($"menuItems referencia una accion inexistente: {menuItem}");
                    }
                }
            }
        }

        private static List<UiActionDto> FlattenMenuActions(IEnumerable<UiActionDto> menuActions)
        {
            var result = new List<UiActionDto>();
            foreach (var action in menuActions)
            {
                result.Add(action);
                if (action.Children?.Count > 0)
                {
                    result.AddRange(FlattenMenuActions(action.Children));
                }
            }

            return result;
        }

        private static List<string> ToMenuItemIds(object menuItemsValue)
        {
            if (menuItemsValue is string[] array)
            {
                return array.Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
            }

            if (menuItemsValue is IEnumerable<string> enumerable)
            {
                return enumerable.Where(value => !string.IsNullOrWhiteSpace(value)).ToList();
            }

            if (menuItemsValue is IEnumerable rawEnumerable)
            {
                var values = new List<string>();
                foreach (var item in rawEnumerable)
                {
                    if (item is string value && !string.IsNullOrWhiteSpace(value))
                    {
                        values.Add(value);
                        continue;
                    }

                    throw new InvalidOperationException("BehaviorConfig.menuItems solo admite List<string> o string[].");
                }

                return values;
            }

            throw new InvalidOperationException("BehaviorConfig.menuItems tiene un formato invalido.");
        }

        private static AppResponses<DynamicUiTableDto> Validation(string field, string message) => new()
        {
            success = false,
            message = message,
            data = null!,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static AppResponses<DynamicUiTableDto> FromFailure<T>(
            AppResponses<T> source,
            string fallbackMessage) => new()
        {
            success = false,
            message = string.IsNullOrWhiteSpace(source.message) ? fallbackMessage : source.message,
            data = null!,
            errors = source.errors ?? [new AppError { Field = "workflowInbox", Message = fallbackMessage, Type = "Functional" }]
        };

        private static AppResponses<WorkflowInboxExportFileDto> ValidationExportFile(string field, string message) => new()
        {
            success = false,
            message = message,
            data = null!,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static AppResponses<WorkflowInboxExportFileDto> FromExportFailure<T>(
            AppResponses<T> source,
            string fallbackMessage) => new()
        {
            success = false,
            message = string.IsNullOrWhiteSpace(source.message) ? fallbackMessage : source.message,
            data = null!,
            errors = source.errors ?? [new AppError { Field = "workflowInboxExport", Message = fallbackMessage, Type = "Functional" }]
        };

        private static AppResponses<WorkflowInboxAutocompleteResponseDto> ValidationAutocompleteResponse(string field, string message) => new()
        {
            success = false,
            message = message,
            data = null!,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }]
        };

        private static AppResponses<WorkflowInboxAutocompleteResponseDto> FromAutocompleteFailure<T>(
            AppResponses<T> source,
            string fallbackMessage) => new()
        {
            success = false,
            message = string.IsNullOrWhiteSpace(source.message) ? fallbackMessage : source.message,
            data = null!,
            errors = source.errors ?? [new AppError { Field = "workflowInboxAutocomplete", Message = fallbackMessage, Type = "Functional" }]
        };

        private static string? NormalizeExportFormat(string? format)
        {
            if (string.IsNullOrWhiteSpace(format))
            {
                return WorkflowInboxExportFormats.Csv;
            }

            return format.Trim().ToLowerInvariant() switch
            {
                WorkflowInboxExportFormats.Csv => WorkflowInboxExportFormats.Csv,
                WorkflowInboxExportFormats.Xlsx => WorkflowInboxExportFormats.Xlsx,
                WorkflowInboxExportFormats.Pdf => WorkflowInboxExportFormats.Pdf,
                _ => null
            };
        }

        private static string? NormalizeExportMode(string? exportMode)
        {
            if (string.IsNullOrWhiteSpace(exportMode))
            {
                return WorkflowInboxExportModes.AllMatching;
            }

            return exportMode.Trim() switch
            {
                var mode when string.Equals(mode, WorkflowInboxExportModes.AllMatching, StringComparison.OrdinalIgnoreCase)
                    => WorkflowInboxExportModes.AllMatching,
                var mode when string.Equals(mode, WorkflowInboxExportModes.CurrentPage, StringComparison.OrdinalIgnoreCase)
                    => WorkflowInboxExportModes.CurrentPage,
                _ => null
            };
        }

        private static IReadOnlyList<string> BuildExportHeaderKeys(IEnumerable<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var keys = new List<string>();

            foreach (var key in dynamicColumns
                .Where(column => column.IsVisible)
                .OrderBy(column => column.Order)
                .Select(column => column.Key)
                .Where(key => !string.IsNullOrWhiteSpace(key)))
            {
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                {
                    keys.Add(key);
                }
            }

            foreach (var staticKey in new[] { "fecha_inicio", "ESTADO" })
            {
                if (!keys.Contains(staticKey, StringComparer.OrdinalIgnoreCase))
                {
                    keys.Add(staticKey);
                }
            }

            return keys;
        }
    }

    internal static class WorkflowInboxCsvBuilder
    {
        public static byte[] Build(
            IReadOnlyList<string> headerKeys,
            IReadOnlyList<Dictionary<string, object?>> rows)
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Join(",", headerKeys.Select(EscapeCsv)));

            foreach (var row in rows)
            {
                var values = headerKeys
                    .Select(header => row.TryGetValue(header, out var value) ? value : null)
                    .Select(FormatCsvValue);

                sb.AppendLine(string.Join(",", values));
            }

            return Encoding.UTF8.GetBytes(sb.ToString());
        }

        public static string SanitizeFileNameSegment(string value)
        {
            var sanitized = new string(value
                .Trim()
                .Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)
                .ToArray());

            sanitized = sanitized.Replace(' ', '_');
            return string.IsNullOrWhiteSpace(sanitized) ? "workflow_inbox" : sanitized;
        }

        private static string FormatCsvValue(object? value)
        {
            if (value == null || value == DBNull.Value)
            {
                return string.Empty;
            }

            return value switch
            {
                DateTime dateTime => EscapeCsv(dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                IFormattable formattable => EscapeCsv(formattable.ToString(null, CultureInfo.InvariantCulture)),
                _ => EscapeCsv(value.ToString() ?? string.Empty)
            };
        }

        private static string EscapeCsv(string value)
        {
            if (value.IndexOfAny([',', '"', '\r', '\n']) >= 0)
            {
                return $"\"{value.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
            }

            return value;
        }
    }

    internal sealed class WorkflowInboxExportDocumentContext
    {
        public required string Format { get; init; }
        public required string ReportTitle { get; init; }
        public required IReadOnlyList<string> HeaderKeys { get; init; }
        public required IReadOnlyList<Dictionary<string, object?>> Rows { get; init; }
        public required int TotalRecords { get; init; }
        public required DateTime GeneratedAtUtc { get; init; }
        public required int RequestedByUserId { get; init; }
        public required WorkflowInboxExportRequestDto Request { get; init; }
    }

    internal static class WorkflowInboxExportDocumentBuilder
    {
        private const string ModuleName = "workflow_inbox";
        private const string SharedLogoRelativePath = "DocuArchiCore\\wwwroot\\stylesCSS\\Images\\contasoft.png";
        private const string LocalLogoRelativePath = "wwwroot\\stylesCSS\\Images\\contasoft.png";
        private static readonly byte[] FallbackLogoBytes = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAusB9p2YSmkAAAAASUVORK5CYII=");

        public static WorkflowInboxExportFileDto Build(WorkflowInboxExportDocumentContext context)
        {
            var metadata = BuildMetadata(context);
            var fileNameBase = BuildFileNameBase(context.ReportTitle);
            var fileName = BuildFileName(fileNameBase, context.Format, context.GeneratedAtUtc);

            return context.Format switch
            {
                WorkflowInboxExportFormats.Csv => new WorkflowInboxExportFileDto
                {
                    Format = WorkflowInboxExportFormats.Csv,
                    ContentType = "text/csv",
                    FileName = fileName,
                    FileBytes = WorkflowInboxCsvBuilder.Build(context.HeaderKeys, context.Rows),
                    TotalRecords = context.TotalRecords
                },
                WorkflowInboxExportFormats.Xlsx => new WorkflowInboxExportFileDto
                {
                    Format = WorkflowInboxExportFormats.Xlsx,
                    ContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                    FileName = fileName,
                    FileBytes = BuildXlsx(context, metadata),
                    TotalRecords = context.TotalRecords
                },
                WorkflowInboxExportFormats.Pdf => new WorkflowInboxExportFileDto
                {
                    Format = WorkflowInboxExportFormats.Pdf,
                    ContentType = "application/pdf",
                    FileName = fileName,
                    FileBytes = BuildPdf(context, metadata),
                    TotalRecords = context.TotalRecords
                },
                _ => throw new InvalidOperationException($"Formato de exportacion no soportado: {context.Format}")
            };
        }

        private static byte[] BuildXlsx(
            WorkflowInboxExportDocumentContext context,
            WorkflowInboxExportReportMetadata metadata)
        {
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Reporte");

            var currentRow = 1;
            var logoBytes = ResolveLogoBytes();
            if (logoBytes.Length > 0)
            {
                using var imageStream = new MemoryStream(logoBytes, writable: false);
                worksheet.AddPicture(imageStream)
                    .MoveTo(worksheet.Cell(currentRow, 1))
                    .WithSize(180, 60);
            }

            worksheet.Cell(currentRow, 4).Value = metadata.Title;
            worksheet.Cell(currentRow, 4).Style.Font.Bold = true;
            worksheet.Cell(currentRow, 4).Style.Font.FontSize = 16;
            currentRow += 2;

            foreach (var line in metadata.Lines)
            {
                worksheet.Cell(currentRow, 1).Value = line.Label;
                worksheet.Cell(currentRow, 1).Style.Font.Bold = true;
                worksheet.Cell(currentRow, 2).Value = line.Value;
                currentRow++;
            }

            currentRow++;
            for (var index = 0; index < context.HeaderKeys.Count; index++)
            {
                worksheet.Cell(currentRow, index + 1).Value = context.HeaderKeys[index];
                worksheet.Cell(currentRow, index + 1).Style.Font.Bold = true;
                worksheet.Cell(currentRow, index + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#DDEBF7");
            }

            foreach (var row in context.Rows)
            {
                currentRow++;
                for (var index = 0; index < context.HeaderKeys.Count; index++)
                {
                    var key = context.HeaderKeys[index];
                    row.TryGetValue(key, out var value);
                    worksheet.Cell(currentRow, index + 1).Value = FormatCellValue(value);
                }
            }

            worksheet.Columns().AdjustToContents();
            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            return stream.ToArray();
        }

        private static byte[] BuildPdf(
            WorkflowInboxExportDocumentContext context,
            WorkflowInboxExportReportMetadata metadata)
        {
            QuestPDF.Settings.License = LicenseType.Community;
            using var stream = new MemoryStream();
            var logoBytes = ResolveLogoBytes();

            Document.Create(container =>
            {
                container.Page(page =>
                {
                    page.Margin(24);
                    page.Size(PageSizes.A4.Landscape());
                    page.DefaultTextStyle(x => x.FontSize(9));

                    page.Header().Column(column =>
                    {
                        column.Item().Row(row =>
                        {
                            row.RelativeItem(2).Column(textColumn =>
                            {
                                textColumn.Item().Text(metadata.Title).Bold().FontSize(16);
                                foreach (var line in metadata.Lines)
                                {
                                    textColumn.Item().Text($"{line.Label}: {line.Value}");
                                }
                            });

                            row.ConstantItem(140).AlignRight().Height(50).Image(logoBytes);
                        });
                    });

                    page.Content().PaddingTop(12).Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            foreach (var _ in context.HeaderKeys)
                            {
                                columns.RelativeColumn();
                            }
                        });

                        table.Header(header =>
                        {
                            foreach (var key in context.HeaderKeys)
                            {
                                header.Cell().Background(Colors.Blue.Lighten4).Padding(4).Text(key).Bold();
                            }
                        });

                        if (context.Rows.Count == 0)
                        {
                            table.Cell().ColumnSpan((uint)context.HeaderKeys.Count).Padding(6).Text("Sin resultados");
                        }
                        else
                        {
                            foreach (var row in context.Rows)
                            {
                                foreach (var key in context.HeaderKeys)
                                {
                                    row.TryGetValue(key, out var value);
                                    table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(FormatCellValue(value));
                                }
                            }
                        }
                    });
                });
            }).GeneratePdf(stream);

            return stream.ToArray();
        }

        private static WorkflowInboxExportReportMetadata BuildMetadata(WorkflowInboxExportDocumentContext context)
        {
            var title = string.IsNullOrWhiteSpace(context.ReportTitle)
                ? "Workflow Inbox"
                : context.ReportTitle.Trim();

            return new WorkflowInboxExportReportMetadata
            {
                Title = title,
                Lines =
                [
                    new WorkflowInboxExportMetadataLine("Modulo", ModuleName),
                    new WorkflowInboxExportMetadataLine("Generado", context.GeneratedAtUtc.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)),
                    new WorkflowInboxExportMetadataLine("Usuario", context.RequestedByUserId.ToString(CultureInfo.InvariantCulture)),
                    new WorkflowInboxExportMetadataLine("Filtros", BuildFiltersSummary(context.Request)),
                    new WorkflowInboxExportMetadataLine("Orden", BuildSortSummary(context.Request)),
                    new WorkflowInboxExportMetadataLine("Total", context.TotalRecords.ToString(CultureInfo.InvariantCulture))
                ]
            };
        }

        private static string BuildFiltersSummary(WorkflowInboxExportRequestDto request)
        {
            var filters = new List<string>();

            if (!string.IsNullOrWhiteSpace(request.EstadoTramite) &&
                !string.Equals(request.EstadoTramite, "Todos", StringComparison.OrdinalIgnoreCase))
            {
                filters.Add($"Estado={request.EstadoTramite.Trim()}");
            }

            if (!string.IsNullOrWhiteSpace(request.Search))
            {
                filters.Add($"SearchType={request.SearchType}");
                filters.Add($"Search={request.Search.Trim()}");
            }

            if (request.StructuredFilters?.Count > 0)
            {
                filters.Add($"StructuredFilters={request.StructuredFilters.Count}");
            }

            return filters.Count == 0 ? "Sin filtros adicionales" : string.Join(" | ", filters);
        }

        private static string BuildSortSummary(WorkflowInboxExportRequestDto request)
        {
            var sortField = string.IsNullOrWhiteSpace(request.SortField)
                ? "fecha_inicio"
                : request.SortField.Trim();
            var sortDir = string.IsNullOrWhiteSpace(request.SortDir)
                ? "ASC"
                : request.SortDir.Trim().ToUpperInvariant();

            return $"{sortField} {sortDir}";
        }

        private static string BuildFileNameBase(string? reportTitle)
        {
            return string.IsNullOrWhiteSpace(reportTitle)
                ? ModuleName
                : WorkflowInboxCsvBuilder.SanitizeFileNameSegment(reportTitle);
        }

        private static string BuildFileName(string fileNameBase, string format, DateTime generatedAtUtc)
            => $"{fileNameBase}_{generatedAtUtc:yyyyMMdd_HHmmss}.{format}";

        private static string? NormalizeExportFormat(string? format)
        {
            if (string.IsNullOrWhiteSpace(format))
            {
                return WorkflowInboxExportFormats.Csv;
            }

            return format.Trim().ToLowerInvariant() switch
            {
                WorkflowInboxExportFormats.Csv => WorkflowInboxExportFormats.Csv,
                WorkflowInboxExportFormats.Xlsx => WorkflowInboxExportFormats.Xlsx,
                WorkflowInboxExportFormats.Pdf => WorkflowInboxExportFormats.Pdf,
                _ => null
            };
        }

        private static IReadOnlyList<string> BuildExportHeaderKeys(IEnumerable<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var keys = new List<string>();

            foreach (var key in dynamicColumns
                .Where(column => column.IsVisible)
                .OrderBy(column => column.Order)
                .Select(column => column.Key)
                .Where(key => !string.IsNullOrWhiteSpace(key)))
            {
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                {
                    keys.Add(key);
                }
            }

            foreach (var staticKey in new[] { "fecha_inicio", "ESTADO" })
            {
                if (!keys.Contains(staticKey, StringComparer.OrdinalIgnoreCase))
                {
                    keys.Add(staticKey);
                }
            }

            return keys;
        }

        private static byte[] ResolveLogoBytes()
        {
            foreach (var candidate in EnumerateLogoCandidatePaths())
            {
                if (File.Exists(candidate))
                {
                    return File.ReadAllBytes(candidate);
                }
            }

            return FallbackLogoBytes;
        }

        private static IEnumerable<string> EnumerateLogoCandidatePaths()
        {
            var currentDirectory = Directory.GetCurrentDirectory();
            var baseDirectory = AppContext.BaseDirectory;

            yield return Path.Combine(currentDirectory, LocalLogoRelativePath);
            yield return Path.Combine(baseDirectory, LocalLogoRelativePath);

            var currentInfo = new DirectoryInfo(currentDirectory);
            while (currentInfo != null)
            {
                yield return Path.Combine(currentInfo.FullName, SharedLogoRelativePath);
                currentInfo = currentInfo.Parent;
            }

            var baseInfo = new DirectoryInfo(baseDirectory);
            while (baseInfo != null)
            {
                yield return Path.Combine(baseInfo.FullName, SharedLogoRelativePath);
                baseInfo = baseInfo.Parent;
            }
        }

        private static string FormatCellValue(object? value)
        {
            if (value == null || value == DBNull.Value)
            {
                return string.Empty;
            }

            return value switch
            {
                DateTime dateTime => dateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                _ => value.ToString() ?? string.Empty
            };
        }
    }

    internal sealed class WorkflowInboxExportReportMetadata
    {
        public required string Title { get; init; }
        public required IReadOnlyList<WorkflowInboxExportMetadataLine> Lines { get; init; }
    }

    internal sealed record WorkflowInboxExportMetadataLine(string Label, string Value);
}
