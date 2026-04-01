using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Workflow.BandejaCorrespondencia;
using MiApp.Repository.DataAccess;

namespace MiApp.Services.Service.Workflow.BandejaCorrespondencia
{
    /// <summary>
    /// Construye QueryOptions para la bandeja dinamica de workflow a partir de metadata resuelta.
    /// </summary>
    public interface IWorkflowInboxQueryBuilder
    {
        /// <summary>
        /// Construye la consulta dinamica de la bandeja workflow sin ejecutar SQL.
        /// </summary>
        /// <param name="request">Solicitud de la tabla dinamica workflow.</param>
        /// <param name="context">Contexto workflow resuelto en backend.</param>
        /// <param name="dynamicColumns">Columnas dinamicas resueltas para la ruta.</param>
        /// <param name="defaultDbAliasWorkflow">Alias de workflow que debe ejecutar la consulta final.</param>
        /// <returns>QueryOptions listo para el DapperCrudEngine.</returns>
        QueryOptions Build(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);
    }

    /// <summary>
    /// Query builder del inbox workflow basado en QueryOptions.
    /// </summary>
    public sealed class WorkflowInboxQueryBuilder : IWorkflowInboxQueryBuilder
    {
        private readonly WorkflowInboxQueryPolicy _policy;

        public WorkflowInboxQueryBuilder()
            : this(new WorkflowInboxQueryPolicy())
        {
        }

        public WorkflowInboxQueryBuilder(WorkflowInboxQueryPolicy policy)
        {
            _policy = policy;
        }

        /// <inheritdoc />
        public QueryOptions Build(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(context);
            ArgumentNullException.ThrowIfNull(dynamicColumns);

            try
            {
                var safeColumns = dynamicColumns
                    .Where(_policy.IsSelectableColumn)
                    .GroupBy(column => column.Key, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToList();

                var limit = ResolveEffectiveLimit(request, context);
                var page = request.Page <= 0 ? 1 : request.Page;

                var options = new QueryOptions
                {
                    TableName = $"dat_adic_tar{_policy.SanitizeRouteName(context.NombreRuta)} DAT",
                    DefaultAlias = defaultDbAliasWorkflow?.Trim() ?? string.Empty,
                    Limit = limit,
                    Offset = (page - 1) * limit,
                    Columns = BuildColumns(safeColumns),
                    Joins =
                    [
                        "INNER JOIN estados_tarea_workflow etw ON etw.Inicio_Tareas_Workflow_id_Tarea = DAT.INICIO_TAREAS_WORKFLOW_ID_TAREA"
                    ],
                    Filters = BuildFilters(request, context),
                    AdvancedFilters = BuildAdvancedFilters(request),
                    RawConditions = BuildRawConditions(request, safeColumns),
                    OrderByFields =
                    [
                        new OrderByField
                        {
                            Column = ResolveColumn(request.SortField, safeColumns) ?? "etw.Fecha_Inicio",
                            Direction = NormalizeSortDirection(request.SortDir)
                        }
                    ]
                };

                return options;
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("Inconsistencia WorkflowInboxQueryBuilder " + ex.Message, ex);
            }
        }

        private static List<string> BuildColumns(IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var columns = new List<string>
            {
                "etw.Inicio_Tareas_Workflow_id_Tarea AS id_tarea",
                "etw.Fecha_Inicio AS fecha_inicio",
                "DAT.ESTADO_TRAMITE AS ESTADO"
            };

            foreach (var column in dynamicColumns.Where(column => column.IsVisible))
            {
                columns.Add($"{column.SqlColumnName} AS {column.Key}");
            }

            return columns;
        }

        private static Dictionary<string, object> BuildFilters(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context)
        {
            var filters = new Dictionary<string, object>
            {
                ["Id_Actividad"] = context.IdActividad,
                ["Id_Usuario"] = context.IdUsuarioWorkflow,
                ["Estado_Tarea"] = 0,
                ["ESTADO_ACTIVIDA_MODULO_RAD"] = 0,
                ["estado_modulo_radicado"] = 1
            };

            if (!string.IsNullOrWhiteSpace(request.EstadoTramite) &&
                !string.Equals(request.EstadoTramite.Trim(), "Todos", StringComparison.OrdinalIgnoreCase))
            {
                filters["estado_tramite"] = request.EstadoTramite.Trim();
            }

            return filters;
        }

        private static List<AdvancedFilterCondition> BuildAdvancedFilters(WorkflowInboxDynamicTableRequestDto request)
        {
            return
            [
                new AdvancedFilterCondition
                {
                    Column = "Fecha_Seleccion",
                    Operators = "IS NULL",
                    Value = DBNull.Value
                },
                new AdvancedFilterCondition
                {
                    Column = "Fecha_Fin",
                    Operators = "IS NULL",
                    Value = DBNull.Value
                }
            ];
        }

        private static int ResolveEffectiveLimit(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context)
        {
            if (context.NumeroTareaLista is > 0)
            {
                return context.NumeroTareaLista.Value;
            }

            return request.PageSize <= 0 ? 1000 : request.PageSize;
        }

        private List<string> BuildRawConditions(
            WorkflowInboxDynamicTableRequestDto request,
            IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var rawConditions = new List<string>();
            var search = request.Search?.Trim();

            if (string.IsNullOrWhiteSpace(search))
            {
                return rawConditions;
            }

            switch (request.TipoConsulta)
            {
                case 2:
                    var likeCondition = ApplyLikeSearch(search, dynamicColumns);
                    if (!string.IsNullOrWhiteSpace(likeCondition))
                    {
                        rawConditions.Add(likeCondition);
                    }
                    break;
                case 3:
                    var advancedCondition = ApplyAdvancedSearch(search, dynamicColumns);
                    if (!string.IsNullOrWhiteSpace(advancedCondition))
                    {
                        rawConditions.Add(advancedCondition);
                    }
                    break;
            }

            return rawConditions;
        }

        private string? ApplyLikeSearch(string search, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var searchableColumns = dynamicColumns
                .Where(column => column.IsVisible && column.IsFilterable && _policy.IsTextDataType(column.DataType))
                .Select(column => _policy.ResolveDynamicSqlColumn(column))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (searchableColumns.Count == 0)
            {
                return null;
            }

            var escapedSearch = _policy.EscapeSqlLiteral(search);
            var clauses = searchableColumns
                .Select(column => $"{column} LIKE '%{escapedSearch}%'");

            return $"AND ({string.Join(" OR ", clauses)})";
        }

        private string? ApplyAdvancedSearch(string search, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var sanitizedExpression = _policy.SanitizeExpression(search, dynamicColumns);
            return string.IsNullOrWhiteSpace(sanitizedExpression)
                ? null
                : $"AND ({sanitizedExpression})";
        }

        private string? ResolveColumn(string? sortField, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            if (string.IsNullOrWhiteSpace(sortField))
            {
                return null;
            }

            return _policy.ResolveColumn(sortField.Trim(), dynamicColumns);
        }

        private static string NormalizeSortDirection(string? sortDir)
        {
            return string.Equals(sortDir?.Trim(), "DESC", StringComparison.OrdinalIgnoreCase)
                ? "DESC"
                : "ASC";
        }
    }

    /// <summary>
    /// Politicas de seguridad y resolucion de columnas para el inbox workflow.
    /// </summary>
    public sealed class WorkflowInboxQueryPolicy
    {
        private static readonly Regex SafeRouteNameRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex IdentifierRegex = new(@"\b[A-Za-z_][A-Za-z0-9_]*\b", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex UnsafeTokenRegex = new(@"(--|/\*|\*/|;|\b(drop|delete|update|insert|alter|exec|execute|union|truncate|merge|create)\b)", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex InvalidExpressionCharsRegex = new(@"[^A-Za-z0-9_\s\(\)\.<>=!'\-+%]", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private static readonly HashSet<string> AllowedExpressionKeywords = new(StringComparer.OrdinalIgnoreCase)
        {
            "AND",
            "OR",
            "NOT",
            "LIKE",
            "IN",
            "IS",
            "NULL",
            "BETWEEN",
            "TRUE",
            "FALSE"
        };

        public bool IsSelectableColumn(WorkflowDynamicColumnDefinitionDto? column)
        {
            return column != null &&
                !string.IsNullOrWhiteSpace(column.Key) &&
                !string.IsNullOrWhiteSpace(column.ColumnName) &&
                !string.IsNullOrWhiteSpace(column.SqlColumnName);
        }

        public bool IsTextDataType(string? dataType)
        {
            return string.Equals(dataType?.Trim(), "text", StringComparison.OrdinalIgnoreCase);
        }

        public string EscapeSqlLiteral(string value)
        {
            return value.Replace("'", "''", StringComparison.Ordinal);
        }

        public string ResolveDynamicSqlColumn(WorkflowDynamicColumnDefinitionDto column)
        {
            var sqlColumn = column.SqlColumnName?.Trim();
            if (!string.IsNullOrWhiteSpace(sqlColumn))
            {
                return sqlColumn;
            }

            return $"DAT.{column.ColumnName.Trim()}";
        }

        public string SanitizeRouteName(string? routeName)
        {
            var normalized = routeName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalized))
            {
                throw new ArgumentException("NombreRuta requerido", nameof(routeName));
            }

            if (!SafeRouteNameRegex.IsMatch(normalized))
            {
                throw new ArgumentException("NombreRuta invalido", nameof(routeName));
            }

            return normalized;
        }

        public string? ResolveColumn(string sortField, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            if (string.Equals(sortField, "fecha_inicio", StringComparison.OrdinalIgnoreCase))
            {
                return "etw.Fecha_Inicio";
            }

            if (string.Equals(sortField, "ESTADO", StringComparison.OrdinalIgnoreCase))
            {
                return "DAT.ESTADO_TRAMITE";
            }

            if (string.Equals(sortField, "id_tarea", StringComparison.OrdinalIgnoreCase))
            {
                return "etw.Inicio_Tareas_Workflow_id_Tarea";
            }

            var dynamicColumn = dynamicColumns.FirstOrDefault(column =>
                string.Equals(column.Key, sortField, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.ColumnName, sortField, StringComparison.OrdinalIgnoreCase));

            return dynamicColumn == null ? null : ResolveDynamicSqlColumn(dynamicColumn);
        }

        public string? SanitizeExpression(string expression, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            if (string.IsNullOrWhiteSpace(expression))
            {
                return null;
            }

            var trimmedExpression = expression.Trim();
            if (UnsafeTokenRegex.IsMatch(trimmedExpression) || InvalidExpressionCharsRegex.IsMatch(trimmedExpression))
            {
                return null;
            }

            var allowedColumns = BuildAllowedColumns(dynamicColumns);
            foreach (Match match in IdentifierRegex.Matches(trimmedExpression))
            {
                var token = match.Value;
                if (AllowedExpressionKeywords.Contains(token))
                {
                    continue;
                }

                if (!allowedColumns.ContainsKey(token))
                {
                    return null;
                }
            }

            return IdentifierRegex.Replace(trimmedExpression, match =>
            {
                var token = match.Value;
                if (AllowedExpressionKeywords.Contains(token))
                {
                    return token.ToUpperInvariant();
                }

                return allowedColumns.TryGetValue(token, out var resolvedColumn)
                    ? resolvedColumn
                    : token;
            });
        }

        private Dictionary<string, string> BuildAllowedColumns(IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var allowedColumns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["fecha_inicio"] = "etw.Fecha_Inicio",
                ["ESTADO"] = "DAT.ESTADO_TRAMITE",
                ["id_tarea"] = "etw.Inicio_Tareas_Workflow_id_Tarea"
            };

            foreach (var column in dynamicColumns.Where(IsSelectableColumn))
            {
                var resolvedColumn = ResolveDynamicSqlColumn(column);
                allowedColumns[column.Key.Trim()] = resolvedColumn;
                allowedColumns[column.ColumnName.Trim()] = resolvedColumn;
            }

            return allowedColumns;
        }
    }
}
