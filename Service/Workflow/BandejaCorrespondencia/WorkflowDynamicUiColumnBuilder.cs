using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using System.Globalization;
using System.Text;

namespace MiApp.Services.Service.Workflow.BandejaCorrespondencia
{
    /// <summary>
    /// Transforma metadata dinamica de workflow en columnas UI compatibles con DynamicUiTableDto.
    /// </summary>
    public interface IWorkflowDynamicUiColumnBuilder
    {
        /// <summary>
        /// Construye columnas UI dinamicas y estaticas para la bandeja de workflow.
        /// </summary>
        List<UiColumnDto> Build(List<WorkflowDynamicColumnDefinitionDto> columns);
    }

    /// <summary>
    /// Builder en memoria para columnas de la bandeja de gestion de correspondencia.
    /// </summary>
    public sealed class WorkflowDynamicUiColumnBuilder : IWorkflowDynamicUiColumnBuilder
    {
        private const int DynamicTextWidth = 220;
        private const int DynamicDateWidth = 170;
        private const int DynamicNumberWidth = 130;

        /// <inheritdoc />
        public List<UiColumnDto> Build(List<WorkflowDynamicColumnDefinitionDto> columns)
        {
            var dynamicColumns = (columns ?? [])
                .OrderBy(c => c.Order)
                .Select(MapDynamicColumn)
                .ToList();

            var allColumns = dynamicColumns
                .Concat(BuildStaticColumns())
                .GroupBy(c => c.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.Order)
                .ToList();

            return allColumns;
        }

        private static UiColumnDto MapDynamicColumn(WorkflowDynamicColumnDefinitionDto column)
        {
            var normalizedType = NormalizeType(column.DataType);
            var header = BuildHeader(column.ColumnName);

            return new UiColumnDto
            {
                Key = column.Key,
                ColumnName = column.ColumnName,
                DataIndex = column.Key,
                Field = column.Key,
                HeaderName = header,
                Title = header,
                DataType = normalizedType,
                RenderType = ResolveRender(normalizedType),
                Visible = column.IsVisible,
                Sortable = column.IsSortable,
                Order = column.Order,
                Width = ResolveWidth(normalizedType),
                Align = ResolveAlign(normalizedType),
                Filterable = column.IsFilterable,
                FilterType = ResolveFilter(normalizedType, column.IsFilterable),
                AgGridFilterType = ResolveAgFilter(normalizedType, column.IsFilterable)
            };
        }

        private static IEnumerable<UiColumnDto> BuildStaticColumns()
        {
            yield return new UiColumnDto
            {
                Key = "id_tarea",
                ColumnName = "id_tarea",
                DataIndex = "id_tarea",
                Field = "id_tarea",
                HeaderName = "Id Tarea",
                Title = "Id Tarea",
                DataType = "text",
                RenderType = "grid_text",
                Visible = false,
                Sortable = false,
                Order = 9000,
                Width = 120,
                Align = "left",
                Filterable = false,
                FilterType = "none",
                AgGridFilterType = "none"
            };

            yield return new UiColumnDto
            {
                Key = "fecha_inicio",
                ColumnName = "fecha_inicio",
                DataIndex = "fecha_inicio",
                Field = "fecha_inicio",
                HeaderName = "Fecha Inicio",
                Title = "Fecha Inicio",
                DataType = "date",
                RenderType = "grid_datetime",
                Visible = true,
                Sortable = true,
                Order = 9001,
                Width = DynamicDateWidth,
                Align = "left",
                Filterable = true,
                FilterType = "date",
                AgGridFilterType = "agDateColumnFilter"
            };

            yield return new UiColumnDto
            {
                Key = "ESTADO",
                ColumnName = "ESTADO",
                DataIndex = "ESTADO",
                Field = "ESTADO",
                HeaderName = "Estado",
                Title = "Estado",
                DataType = "text",
                RenderType = "grid_text",
                Visible = true,
                Sortable = true,
                Order = 9002,
                Width = 160,
                Align = "left",
                Filterable = true,
                FilterType = "text",
                AgGridFilterType = "agTextColumnFilter"
            };

            yield return new UiColumnDto
            {
                Key = "acciones",
                ColumnName = "acciones",
                DataIndex = "acciones",
                Field = "acciones",
                HeaderName = "Acciones",
                Title = "Acciones",
                DataType = "text",
                RenderType = "grid_actions",
                Visible = true,
                Sortable = false,
                Order = 9003,
                Width = 180,
                Align = "center",
                Pinned = "right",
                LockPinned = true,
                IsActionColumn = true,
                Filterable = false,
                FilterType = "none",
                AgGridFilterType = "none",
                Pinned = "right",
                LockPinned = true
            };
        }

        private static string NormalizeType(string? dataType)
        {
            var normalized = dataType?.Trim().ToLowerInvariant();

            return normalized switch
            {
                "date" => "date",
                "datetime" => "datetime",
                "number" => "number",
                _ => "text"
            };
        }

        private static string ResolveRender(string normalizedType) => normalizedType switch
        {
            "date" => "grid_datetime",
            "datetime" => "grid_datetime",
            "number" => "grid_text",
            _ => "grid_text"
        };

        private static string ResolveFilter(string normalizedType, bool filterable)
        {
            if (!filterable)
            {
                return "none";
            }

            return normalizedType switch
            {
                "date" => "date",
                "datetime" => "date",
                "number" => "number",
                _ => "text"
            };
        }

        private static string ResolveAgFilter(string normalizedType, bool filterable)
        {
            if (!filterable)
            {
                return "none";
            }

            return normalizedType switch
            {
                "date" => "agDateColumnFilter",
                "datetime" => "agDateColumnFilter",
                "number" => "agNumberColumnFilter",
                _ => "agTextColumnFilter"
            };
        }

        private static string ResolveAlign(string normalizedType) => normalizedType switch
        {
            "number" => "right",
            _ => "left"
        };

        private static int ResolveWidth(string normalizedType) => normalizedType switch
        {
            "date" => DynamicDateWidth,
            "datetime" => DynamicDateWidth,
            "number" => DynamicNumberWidth,
            _ => DynamicTextWidth
        };

        private static string BuildHeader(string? columnName)
        {
            if (string.IsNullOrWhiteSpace(columnName))
            {
                return string.Empty;
            }

            var builder = new StringBuilder();
            char? previous = null;
            foreach (var current in columnName.Trim())
            {
                if (current == '_' || current == '-')
                {
                    builder.Append(' ');
                }
                else if (previous.HasValue && char.IsLower(previous.Value) && char.IsUpper(current))
                {
                    builder.Append(' ').Append(current);
                }
                else
                {
                    builder.Append(current);
                }

                previous = current;
            }

            return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(builder.ToString().Trim().ToLowerInvariant());
        }
    }
}
