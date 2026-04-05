using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.UI.MuiTable;

namespace MiApp.Services.Service.UI.MuiTable
{
    public interface IDynamicUiTableBuilder
    {
        Task<DynamicUiTableDto> BuildAsync(DynamicUiTableBuildInput input);
        Task<DynamicUiRowsOnlyDto> BuildRowsOnlyAsync(DynamicUiTableBuildInput input);
    }

    public interface IDynamicUiTableService
    {
        Task<AppResponses<object>> QueryAsync(DynamicUiTableQueryRequestDto req);
        Task<AppResponses<object>> ExecuteActionAsync(ExecuteUiActionRequestDto req);
    }

    public interface IDynamicUiTableHandler
    {
        string TableId { get; }
        Task<(List<object> rows, int total)> GetRowsAsync(DynamicUiTableQueryRequestDto req);
        List<UiActionDto> GetActions(DynamicUiTableQueryRequestDto req);
        List<UiCellActionDto> GetCellActions(DynamicUiTableQueryRequestDto req);
        Task<AppResponses<object>> ExecuteActionAsync(ExecuteUiActionRequestDto req);
        List<UiColumnDto>? GetFixedColumns();
    }

    public sealed class DynamicUiTableBuildInput
    {
        public required DynamicUiTableQueryRequestDto Request { get; set; }
        public required List<object> Rows { get; set; }
        public required int Total { get; set; }
        public required List<UiActionDto> Actions { get; set; }
        public List<UiActionDto> MenuActions { get; set; } = [];
        public required List<UiCellActionDto> CellActions { get; set; }
        public required List<UiColumnDto> Columns { get; set; }
        public List<UiActionDto> MenuActions { get; set; } = [];
    }

    public sealed class DynamicUiTableBuilder : IDynamicUiTableBuilder
    {
        private readonly IUiTableConfigRepository _uiTableConfigRepository;

        public DynamicUiTableBuilder(IUiTableConfigRepository uiTableConfigRepository)
        {
            _uiTableConfigRepository = uiTableConfigRepository;
        }

        public async Task<DynamicUiTableDto> BuildAsync(DynamicUiTableBuildInput input)
        {
            var columns = input.Columns;
            if (input.Request.UseColumnConfigFromDb)
            {
                columns = await _uiTableConfigRepository.GetColumnsAsync(input.Request.DefaultDbAlias, input.Request.TableId);
            }

            columns = columns
                .Select(NormalizeColumn)
                .OrderBy(c => c.Order)
                .ToList();
            if (!columns.Any(c => c.IsActionColumn))
            {
                columns.Add(NormalizeColumn(new UiColumnDto
                {
                    Key = "actions",
                    ColumnName = "actions",
                    Field = "actions",
                    DataIndex = "actions",
                    HeaderName = "Opciones",
                    Title = "Opciones",
                    DataType = "custom",
                    RenderType = "custom",
                    Visible = true,
                    Sortable = false,
                    Order = columns.Count + 1,
                    Width = 140,
                    Align = "center",
                    IsActionColumn = true,
                    Filterable = false,
                    FilterType = "none"
                }));
            }

            var rowDtos = input.Rows.Select(ToUiRow).ToList();
            var table = new DynamicUiTableDto
            {
                TableId = input.Request.TableId,
                Title = input.Request.TableId,
                Columns = columns,
                Rows = rowDtos,
                ToolbarActions = input.Actions.Where(a => a.Placement == "toolbar").ToList(),
                BulkActions = input.Actions.Where(a => a.Placement == "bulk").ToList(),
                RowActions = input.Actions.Where(a => a.Placement == "row").ToList(),
                MenuActions = input.MenuActions,
                CellActions = input.CellActions,
                MenuActions = input.MenuActions,
                UserClaims = input.Request.UserClaims,
                Pagination = new PaginationDto
                {
                    Page = input.Request.Page,
                    PageSize = input.Request.PageSize,
                    Total = input.Total
                },
                Sorting = new SortingDto
                {
                    SortField = input.Request.SortField,
                    SortDir = input.Request.SortDir
                }
            };

            return table;
        }

        public Task<DynamicUiRowsOnlyDto> BuildRowsOnlyAsync(DynamicUiTableBuildInput input)
        {
            var rows = input.Rows.Select(ToUiRow).ToList();
            return Task.FromResult(new DynamicUiRowsOnlyDto
            {
                TableId = input.Request.TableId,
                Rows = rows,
                Pagination = new PaginationDto
                {
                    Page = input.Request.Page,
                    PageSize = input.Request.PageSize,
                    Total = input.Total
                }
            });
        }

        private static UiRowDto ToUiRow(object row)
        {
            if (row is Dictionary<string, object?> dict)
            {
                var idValue = dict.TryGetValue("id", out var value) ? value?.ToString() ?? string.Empty : string.Empty;
                return new UiRowDto { Id = idValue, Values = dict };
            }

            var map = row.GetType().GetProperties().ToDictionary(p => p.Name, p => p.GetValue(row));
            var id = map.TryGetValue("id", out var v) ? v?.ToString() ?? string.Empty : string.Empty;
            return new UiRowDto
            {
                Id = id,
                Values = map.ToDictionary(k => k.Key, k => (object?)k.Value)
            };
        }

        private static UiColumnDto NormalizeColumn(UiColumnDto column)
        {
            if (string.IsNullOrWhiteSpace(column.Key))
            {
                column.Key = !string.IsNullOrWhiteSpace(column.ColumnName) ? column.ColumnName : column.DataIndex;
            }

            if (string.IsNullOrWhiteSpace(column.ColumnName))
            {
                column.ColumnName = !string.IsNullOrWhiteSpace(column.DataIndex) ? column.DataIndex : column.Key;
            }

            if (string.IsNullOrWhiteSpace(column.Field))
            {
                column.Field = !string.IsNullOrWhiteSpace(column.ColumnName) ? column.ColumnName : column.Key;
            }

            if (string.IsNullOrWhiteSpace(column.DataIndex))
            {
                column.DataIndex = !string.IsNullOrWhiteSpace(column.ColumnName) ? column.ColumnName : column.Key;
            }

            if (string.IsNullOrWhiteSpace(column.HeaderName))
            {
                column.HeaderName = !string.IsNullOrWhiteSpace(column.Title) ? column.Title : column.Key;
            }

            if (string.IsNullOrWhiteSpace(column.Title))
            {
                column.Title = !string.IsNullOrWhiteSpace(column.HeaderName) ? column.HeaderName : column.Key;
            }

            column.Pinned = NormalizePinned(column.Pinned);

            if (column.IsActionColumn)
            {
                column.Filterable = false;
                column.FilterType = "none";
                column.AgGridFilterType = "none";
                return column;
            }

            var inferredFilterType = InferFilterType(column);

            if (string.IsNullOrWhiteSpace(column.FilterType) ||
                (string.Equals(column.FilterType, "text", StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(inferredFilterType, "text", StringComparison.OrdinalIgnoreCase)))
            {
                column.FilterType = inferredFilterType;
            }

            if (!column.Filterable)
            {
                column.FilterType = "none";
            }

            if (string.IsNullOrWhiteSpace(column.AgGridFilterType))
            {
                column.AgGridFilterType = InferAgGridFilterType(column);
            }

            return column;
        }

        private static string InferFilterType(UiColumnDto column)
        {
            if (string.Equals(column.RenderType, "custom", StringComparison.OrdinalIgnoreCase))
            {
                return "none";
            }

            if (string.Equals(column.DataType, "datetime", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.RenderType, "grid_datetime", StringComparison.OrdinalIgnoreCase))
            {
                return "datetime";
            }

            if (string.Equals(column.DataType, "date", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.RenderType, "grid_date", StringComparison.OrdinalIgnoreCase))
            {
                return "date";
            }

            if (string.Equals(column.DataType, "number", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.RenderType, "grid_chip", StringComparison.OrdinalIgnoreCase))
            {
                return "select";
            }

            return "text";
        }

        private static string InferAgGridFilterType(UiColumnDto column)
        {
            if (!column.Filterable || string.Equals(column.FilterType, "none", StringComparison.OrdinalIgnoreCase))
            {
                return "none";
            }

            if (string.Equals(column.FilterType, "date", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.FilterType, "datetime", StringComparison.OrdinalIgnoreCase))
            {
                return "agDateColumnFilter";
            }

            if (string.Equals(column.FilterType, "select", StringComparison.OrdinalIgnoreCase))
            {
                return "agSetColumnFilter";
            }

            if (string.Equals(column.DataType, "number", StringComparison.OrdinalIgnoreCase))
            {
                return "agNumberColumnFilter";
            }

            return "agTextColumnFilter";
        }

        private static string? NormalizePinned(string? pinned)
        {
            if (string.IsNullOrWhiteSpace(pinned))
            {
                return null;
            }

            return pinned.Trim().ToLowerInvariant() switch
            {
                "left" => "left",
                "right" => "right",
                _ => null
            };
        }
    }

    public sealed class DynamicUiTableService : IDynamicUiTableService
    {
        private readonly IDynamicUiTableBuilder _builder;
        private readonly Dictionary<string, IDynamicUiTableHandler> _handlers;

        public DynamicUiTableService(IDynamicUiTableBuilder builder, IEnumerable<IDynamicUiTableHandler> handlers)
        {
            _builder = builder;
            _handlers = handlers.ToDictionary(h => h.TableId, StringComparer.OrdinalIgnoreCase);
        }

        public async Task<AppResponses<object>> QueryAsync(DynamicUiTableQueryRequestDto req)
        {
            if (string.IsNullOrWhiteSpace(req.TableId))
            {
                return Validation("TableId", "TableId requerido");
            }

            if (req.Page <= 0 || req.PageSize <= 0 || req.PageSize > 200)
            {
                return Validation("Page/PageSize", "Parametros de paginacion invalidos");
            }

            if (!_handlers.TryGetValue(req.TableId, out var handler))
            {
                return Validation("TableId", "No existe handler para TableId");
            }

            var fixedColumns = handler.GetFixedColumns() ?? req.FixedColumns ?? [];
            if (!string.IsNullOrWhiteSpace(req.SortField) && fixedColumns.Count > 0)
            {
                var allowed = fixedColumns.Select(c => c.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (!allowed.Contains(req.SortField))
                {
                    return Validation("SortField", "SortField no permitido para TableId");
                }
            }

            try
            {
                var (rows, total) = await handler.GetRowsAsync(req);
                if (rows.Count == 0)
                {
                    return new AppResponses<object>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null!
                    };
                }

                var input = new DynamicUiTableBuildInput
                {
                    Request = req,
                    Rows = rows,
                    Total = total,
                    Actions = handler.GetActions(req),
                    CellActions = handler.GetCellActions(req),
                    Columns = fixedColumns
                };

                if (req.IncludeConfig)
                {
                    var dto = await _builder.BuildAsync(input);
                    return new AppResponses<object> { success = true, message = "OK", errors = [], data = dto };
                }

                var rowsOnly = await _builder.BuildRowsOnlyAsync(input);
                return new AppResponses<object> { success = true, message = "OK", errors = [], data = rowsOnly };
            }
            catch (Exception ex)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Error al consultar DynamicUiTable",
                    errors = [new AppError { Field = "QueryAsync", Message = ex.Message, Type = "Exception" }],
                    data = null!
                };
            }
        }

        public async Task<AppResponses<object>> ExecuteActionAsync(ExecuteUiActionRequestDto req)
        {
            if (string.IsNullOrWhiteSpace(req.TableId) || string.IsNullOrWhiteSpace(req.ActionId))
            {
                return Validation("TableId/ActionId", "TableId y ActionId requeridos");
            }

            if (!_handlers.TryGetValue(req.TableId, out var handler))
            {
                return Validation("TableId", "No existe handler para TableId");
            }

            try
            {
                return await handler.ExecuteActionAsync(req);
            }
            catch (Exception ex)
            {
                return new AppResponses<object>
                {
                    success = false,
                    message = "Error al ejecutar accion",
                    errors = [new AppError { Field = "ExecuteActionAsync", Message = ex.Message, Type = "Exception" }],
                    data = null!
                };
            }
        }

        private static AppResponses<object> Validation(string field, string message) => new()
        {
            success = false,
            message = message,
            errors = [new AppError { Field = field, Message = message, Type = "Validation" }],
            data = null!
        };
    }

    public sealed class DefaultDynamicUiTableHandler : IDynamicUiTableHandler
    {
        public string TableId => "default";

        public Task<(List<object> rows, int total)> GetRowsAsync(DynamicUiTableQueryRequestDto req)
            => Task.FromResult((new List<object>(), 0));

        public List<UiActionDto> GetActions(DynamicUiTableQueryRequestDto req)
            => [];

        public List<UiCellActionDto> GetCellActions(DynamicUiTableQueryRequestDto req)
            => [];

        public Task<AppResponses<object>> ExecuteActionAsync(ExecuteUiActionRequestDto req)
            => Task.FromResult(new AppResponses<object>
            {
                success = false,
                message = "Action no implementada para TableId",
                errors = [new AppError { Field = "ActionId", Message = "Action no implementada para TableId", Type = "Validation" }],
                data = null!
            });

        public List<UiColumnDto>? GetFixedColumns()
            => [];
    }
}
