using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.Workflow.BandejaCorrespondencia;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.UI.MuiTable;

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
        Task<AppResponses<List<Dictionary<string, object?>>>> GetInboxAsync(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);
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
        public async Task<AppResponses<List<Dictionary<string, object?>>>> GetInboxAsync(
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

                var result = await _dapperCrudEngine.GetAllAsync<object>(queryOptions);
                if (result == null || !result.Success)
                {
                    return new AppResponses<List<Dictionary<string, object?>>>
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

                var rows = NormalizeRows(result.Data);
                return new AppResponses<List<Dictionary<string, object?>>>
                {
                    success = true,
                    message = rows.Count == 0 ? "Sin resultados" : "OK",
                    data = rows,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<Dictionary<string, object?>>>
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

        private static AppResponses<List<Dictionary<string, object?>>> Validation(string field, string message) => new()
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

                var rows = inboxResult.data ?? [];
                if (rows.Count == 0)
                {
                    return new AppResponses<DynamicUiTableDto>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = null!,
                        errors = []
                    };
                }

                var uiColumns = _workflowDynamicUiColumnBuilder.Build(dynamicColumns);
                var table = await _dynamicUiTableBuilder.BuildAsync(new DynamicUiTableBuildInput
                {
                    Request = new DynamicUiTableQueryRequestDto
                    {
                        TableId = internalRequest.TableId,
                        DefaultDbAlias = defaultDbAlias,
                        Page = internalRequest.Page <= 0 ? 1 : internalRequest.Page,
                        PageSize = internalRequest.PageSize <= 0 ? rows.Count : internalRequest.PageSize,
                        SortField = internalRequest.SortField,
                        SortDir = internalRequest.SortDir,
                        Search = internalRequest.Search,
                        IncludeConfig = true,
                        UseColumnConfigFromDb = false
                    },
                    Rows = rows.Select(ToUiRowPayload).Cast<object>().ToList(),
                    Total = rows.Count,
                    Actions = [],
                    CellActions = BuildCellActions(),
                    Columns = uiColumns
                });

                return new AppResponses<DynamicUiTableDto>
                {
                    success = true,
                    message = "OK",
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

        private static Dictionary<string, object?> ToUiRowPayload(Dictionary<string, object?> row)
        {
            return new Dictionary<string, object?>(row, StringComparer.OrdinalIgnoreCase);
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
                            "gestionar_tramite_menu",
                            "reasignar_tramite",
                            "redireccionar_externo",
                            "archivar_tramite"
                        }
                    }
                }
            }
        ];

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
    }
}
