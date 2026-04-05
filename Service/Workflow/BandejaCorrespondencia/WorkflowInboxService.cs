using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Workflow.BandejaCorrespondencia;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.UI.MuiTable;
using System.Collections;
using System.Globalization;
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
        /// Exporta la bandeja workflow del usuario autenticado como CSV.
        /// </summary>
        Task<AppResponses<WorkflowInboxExportFileDto>> ExportBandejaWorkflowCsvAsync(
            WorkflowInboxExportRequestDto request,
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

        public async Task<AppResponses<WorkflowInboxExportFileDto>> ExportBandejaWorkflowCsvAsync(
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

            if (!string.Equals(request.Format?.Trim(), "csv", StringComparison.OrdinalIgnoreCase))
            {
                return ValidationExportFile("format", "Formato de exportacion no soportado");
            }

            if (!string.Equals(request.ExportMode?.Trim(), "allMatching", StringComparison.OrdinalIgnoreCase))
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

                var exportResult = await _workflowInboxRepository.ExportInboxAsync(
                    internalRequest,
                    context,
                    dynamicColumns,
                    defaultDbAliasWorkflow.Trim());

                if (!exportResult.success)
                {
                    return FromExportFailure(exportResult, "No fue posible exportar la bandeja workflow.");
                }

                var fileBytes = WorkflowInboxCsvBuilder.Build(
                    BuildExportHeaderKeys(dynamicColumns),
                    exportResult.data ?? []);

                return new AppResponses<WorkflowInboxExportFileDto>
                {
                    success = true,
                    message = exportResult.data?.Count > 0 ? "OK" : "Sin resultados",
                    data = new WorkflowInboxExportFileDto
                    {
                        ContentType = "text/csv",
                        FileName = BuildExportFileName(request.ReportTitle),
                        FileBytes = fileBytes,
                        TotalRecords = totalResult.data
                    },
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
                            Field = "ExportBandejaWorkflowCsvAsync",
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
                TipoConsulta = request.SearchType,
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
                TipoConsulta = request.SearchType,
                Search = request.Search,
                SortField = request.SortField,
                SortDir = request.SortDir,
                Page = request.Page,
                PageSize = request.PageSize,
                StructuredFilters = request.StructuredFilters ?? []
            };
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

        private static List<string> BuildExportHeaderKeys(IEnumerable<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var headers = new List<string> { "id_tarea", "fecha_inicio", "ESTADO" };
            var seen = new HashSet<string>(headers, StringComparer.OrdinalIgnoreCase);

            foreach (var column in dynamicColumns.Where(column => column.IsVisible))
            {
                var key = column.Key?.Trim();
                if (string.IsNullOrWhiteSpace(key) || !seen.Add(key))
                {
                    continue;
                }

                headers.Add(key);
            }

            return headers;
        }

        private static string BuildExportFileName(string? reportTitle)
        {
            var baseName = string.IsNullOrWhiteSpace(reportTitle)
                ? "workflow_inbox"
                : WorkflowInboxCsvBuilder.SanitizeFileNameSegment(reportTitle);

            return $"{baseName}_{DateTime.UtcNow:yyyyMMdd_HHmmss}.csv";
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
}
