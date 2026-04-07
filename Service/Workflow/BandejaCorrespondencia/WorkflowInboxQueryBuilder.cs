using System.Globalization;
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

        /// <summary>
        /// Construye la consulta de conteo total del inbox workflow reutilizando exactamente los filtros base.
        /// </summary>
        QueryOptions BuildCount(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);

        /// <summary>
        /// Construye la consulta de exportacion reutilizando filtros y columnas.
        /// </summary>
        QueryOptions BuildExport(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow);

        /// <summary>
        /// Construye consultas por columna para sugerencias autocomplete sin materializar filas completas.
        /// </summary>
        IReadOnlyList<QueryOptions> BuildAutocomplete(
            string search,
            int limit,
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
            var shape = BuildBaseShape(request, context, dynamicColumns, defaultDbAliasWorkflow);
            var limit = ResolveEffectiveLimit(request, context);
            var page = request.Page <= 0 ? 1 : request.Page;

            shape.Columns = BuildColumns(shape.SafeColumns);
            shape.Limit = limit;
            shape.Offset = (page - 1) * limit;
            shape.OrderByFields =
            [
                new OrderByField
                {
                    Column = ResolveColumn(request.SortField, shape.SafeColumns) ?? "etw.Fecha_Inicio",
                    Direction = NormalizeSortDirection(request.SortDir)
                }
            ];

            return shape;
        }

        public QueryOptions BuildCount(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            var shape = BuildBaseShape(request, context, dynamicColumns, defaultDbAliasWorkflow);
            shape.RawSelect = "COUNT(1) AS total_count";
            shape.Columns = [];
            shape.Limit = null;
            shape.Offset = null;
            shape.OrderByFields = [];
            return shape;
        }

        public QueryOptions BuildExport(
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            var shape = BuildBaseShape(request, context, dynamicColumns, defaultDbAliasWorkflow);
            var normalizedExportMode = NormalizeExportMode(request.ExportMode);
            shape.Columns = BuildColumns(shape.SafeColumns);
            if (string.Equals(normalizedExportMode, WorkflowInboxExportModes.CurrentPage, StringComparison.OrdinalIgnoreCase))
            {
                var limit = ResolveEffectiveLimit(request, context);
                var page = request.Page <= 0 ? 1 : request.Page;
                shape.Limit = limit;
                shape.Offset = (page - 1) * limit;
            }
            else
            {
                shape.Limit = null;
                shape.Offset = null;
            }
            shape.OrderByFields =
            [
                new OrderByField
                {
                    Column = ResolveColumn(request.SortField, shape.SafeColumns) ?? "etw.Fecha_Inicio",
                    Direction = NormalizeSortDirection(request.SortDir)
                }
            ];

            return shape;
        }

        public IReadOnlyList<QueryOptions> BuildAutocomplete(
            string search,
            int limit,
            WorkflowInboxDynamicTableRequestDto request,
            WorkflowInboxResolvedContextDto context,
            List<WorkflowDynamicColumnDefinitionDto> dynamicColumns,
            string defaultDbAliasWorkflow)
        {
            var normalizedSearch = _policy.NormalizeAutocompleteSearchTerm(search);
            if (normalizedSearch == null || limit <= 0)
            {
                return [];
            }

            var shape = BuildBaseShape(request, context, dynamicColumns, defaultDbAliasWorkflow);
            var escapedSearch = _policy.EscapeLikeLiteral(normalizedSearch);

            return shape.SafeColumns
                .Where(column => column.IsVisible && column.IsFilterable && _policy.IsTextDataType(column.DataType))
                .OrderBy(column => column.Order)
                .ThenBy(column => column.Key, StringComparer.OrdinalIgnoreCase)
                .Select(column => BuildAutocompleteQuery(shape, column, escapedSearch, limit))
                .ToList();
        }

        private WorkflowInboxQueryShape BuildBaseShape(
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

                return new WorkflowInboxQueryShape
                {
                    SafeColumns = safeColumns,
                    TableName = $"dat_adic_tar{_policy.SanitizeRouteName(context.NombreRuta)} DAT",
                    DefaultAlias = defaultDbAliasWorkflow?.Trim() ?? string.Empty,
                    Joins =
                    [
                        "INNER JOIN estados_tarea_workflow etw ON etw.Inicio_Tareas_Workflow_id_Tarea = DAT.INICIO_TAREAS_WORKFLOW_ID_TAREA"
                    ],
                    Filters = BuildFilters(request, context),
                    AdvancedFilters = BuildAdvancedFilters(request),
                    RawConditions = BuildRawConditions(request, safeColumns)
                };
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

        private QueryOptions BuildAutocompleteQuery(
            WorkflowInboxQueryShape shape,
            WorkflowDynamicColumnDefinitionDto column,
            string escapedSearch,
            int limit)
        {
            var sqlColumn = _policy.ResolveDynamicSqlColumn(column);
            var field = _policy.EscapeSqlLiteral(column.Key.Trim());

            return new QueryOptions
            {
                TableName = shape.TableName,
                DefaultAlias = shape.DefaultAlias,
                Joins = [.. shape.Joins],
                Filters = new Dictionary<string, object>(shape.Filters),
                AdvancedFilters = [.. shape.AdvancedFilters],
                RawConditions =
                [
                    .. shape.RawConditions,
                    $"AND {sqlColumn} IS NOT NULL",
                    $"AND {sqlColumn} <> ''",
                    $"AND {sqlColumn} LIKE '{escapedSearch}%'{_policy.LikeEscapeClause}"
                ],
                RawSelect = $"DISTINCT {sqlColumn} AS Value, {sqlColumn} AS Label, '{field}' AS Field",
                Limit = limit,
                OrderByFields =
                [
                    new OrderByField
                    {
                        Column = sqlColumn,
                        Direction = "ASC"
                    }
                ]
            };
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

        private static string NormalizeExportMode(string? exportMode)
        {
            return string.IsNullOrWhiteSpace(exportMode)
                ? WorkflowInboxExportModes.AllMatching
                : exportMode.Trim();
        }

        private List<string> BuildRawConditions(
            WorkflowInboxDynamicTableRequestDto request,
            IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var rawConditions = new List<string>();
            var search = request.Search?.Trim();
            var searchType = NormalizeSearchType(request.TipoConsulta);

            if (!string.IsNullOrWhiteSpace(search))
            {
                switch (searchType)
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
            }

            rawConditions.AddRange(BuildStructuredFilterConditions(request.StructuredFilters, dynamicColumns));
            return rawConditions;
        }

        private static int NormalizeSearchType(int searchType)
        {
            return searchType is 1 or 2 or 3
                ? searchType
                : 1;
        }

        private IEnumerable<string> BuildStructuredFilterConditions(
            IEnumerable<WorkflowStructuredFilterDto>? structuredFilters,
            IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            if (structuredFilters == null)
            {
                yield break;
            }

            foreach (var filter in structuredFilters)
            {
                if (filter == null)
                {
                    continue;
                }

                yield return ApplyStructuredFilter(filter, dynamicColumns);
            }
        }

        private string? ApplyLikeSearch(string search, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var normalizedSearch = _policy.NormalizeLikeSearchTerm(search);
            if (normalizedSearch == null)
            {
                return null;
            }

            var searchableColumns = dynamicColumns
                .Where(column => column.IsVisible && column.IsFilterable && _policy.IsTextDataType(column.DataType))
                .Select(column => _policy.ResolveDynamicSqlColumn(column))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (searchableColumns.Count == 0)
            {
                return null;
            }

            var escapedSearch = _policy.EscapeLikeLiteral(normalizedSearch);
            var clauses = searchableColumns
                .Select(column => $"{column} LIKE '%{escapedSearch}%'{_policy.LikeEscapeClause}");

            return $"AND ({string.Join(" OR ", clauses)})";
        }

        private string? ApplyAdvancedSearch(string search, IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var sanitizedExpression = _policy.SanitizeExpression(search, dynamicColumns);
            return string.IsNullOrWhiteSpace(sanitizedExpression)
                ? null
                : $"AND ({sanitizedExpression})";
        }

        private string ApplyStructuredFilter(
            WorkflowStructuredFilterDto filter,
            IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var descriptor = _policy.ResolveStructuredFilterDescriptor(filter.Field, dynamicColumns);
            var normalizedOperator = _policy.NormalizeStructuredOperator(filter.Operator);

            return normalizedOperator switch
            {
                "eq" => $"AND ({descriptor.SqlColumn} = {_policy.BuildSqlLiteral(filter.Value, descriptor.DataType)})",
                "neq" => $"AND ({descriptor.SqlColumn} <> {_policy.BuildSqlLiteral(filter.Value, descriptor.DataType)})",
                "contains" => $"AND ({descriptor.SqlColumn} LIKE '%{_policy.BuildLikePattern(filter.Value, descriptor.DataType, string.Empty, string.Empty)}%')",
                "startsWith" => $"AND ({descriptor.SqlColumn} LIKE '{_policy.BuildLikePattern(filter.Value, descriptor.DataType, string.Empty, "%")}')",
                "endsWith" => $"AND ({descriptor.SqlColumn} LIKE '{_policy.BuildLikePattern(filter.Value, descriptor.DataType, "%", string.Empty)}')",
                "gt" => $"AND ({descriptor.SqlColumn} > {_policy.BuildComparableLiteral(filter.Value, descriptor.DataType)})",
                "gte" => $"AND ({descriptor.SqlColumn} >= {_policy.BuildComparableLiteral(filter.Value, descriptor.DataType)})",
                "lt" => $"AND ({descriptor.SqlColumn} < {_policy.BuildComparableLiteral(filter.Value, descriptor.DataType)})",
                "lte" => $"AND ({descriptor.SqlColumn} <= {_policy.BuildComparableLiteral(filter.Value, descriptor.DataType)})",
                "between" => $"AND ({descriptor.SqlColumn} BETWEEN {_policy.BuildComparableLiteral(filter.ValueFrom, descriptor.DataType)} AND {_policy.BuildComparableLiteral(filter.ValueTo, descriptor.DataType)})",
                "isNull" => $"AND ({descriptor.SqlColumn} IS NULL)",
                "isNotNull" => $"AND ({descriptor.SqlColumn} IS NOT NULL)",
                _ => throw new InvalidOperationException($"Operador structured filter no soportado: {filter.Operator}")
            };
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

    internal sealed class WorkflowInboxQueryShape : QueryOptions
    {
        public List<WorkflowDynamicColumnDefinitionDto> SafeColumns { get; set; } = [];
    }

    /// <summary>
    /// Politicas de seguridad y resolucion de columnas para el inbox workflow.
    /// </summary>
    public sealed class WorkflowInboxQueryPolicy
    {
        public const int LikeSearchMinLength = 2;
        public const int LikeSearchMaxLength = 100;
        public const int AutocompleteSearchMinLength = 3;
        public const int AutocompleteDefaultLimit = 10;
        public const int AutocompleteMaxLimit = 10;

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

        private static readonly HashSet<string> AllowedStructuredOperators = new(StringComparer.OrdinalIgnoreCase)
        {
            "eq",
            "neq",
            "contains",
            "startsWith",
            "endsWith",
            "gt",
            "gte",
            "lt",
            "lte",
            "between",
            "isNull",
            "isNotNull"
        };

        public string LikeEscapeClause => " ESCAPE '\\'";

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

        public bool IsNumericDataType(string? dataType)
        {
            return string.Equals(dataType?.Trim(), "number", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "numeric", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "int", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "integer", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "decimal", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "double", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "float", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsDateDataType(string? dataType)
        {
            return string.Equals(dataType?.Trim(), "date", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(dataType?.Trim(), "datetime", StringComparison.OrdinalIgnoreCase);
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

        public WorkflowStructuredFilterColumnDescriptor ResolveStructuredFilterDescriptor(
            string? field,
            IReadOnlyCollection<WorkflowDynamicColumnDefinitionDto> dynamicColumns)
        {
            var normalizedField = field?.Trim();
            if (string.IsNullOrWhiteSpace(normalizedField))
            {
                throw new InvalidOperationException("Structured filter requiere Field.");
            }

            if (string.Equals(normalizedField, "fecha_inicio", StringComparison.OrdinalIgnoreCase))
            {
                return new WorkflowStructuredFilterColumnDescriptor("etw.Fecha_Inicio", "datetime");
            }

            if (string.Equals(normalizedField, "ESTADO", StringComparison.OrdinalIgnoreCase))
            {
                return new WorkflowStructuredFilterColumnDescriptor("DAT.ESTADO_TRAMITE", "text");
            }

            if (string.Equals(normalizedField, "id_tarea", StringComparison.OrdinalIgnoreCase))
            {
                return new WorkflowStructuredFilterColumnDescriptor("etw.Inicio_Tareas_Workflow_id_Tarea", "number");
            }

            var dynamicColumn = dynamicColumns.FirstOrDefault(column =>
                string.Equals(column.Key, normalizedField, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.ColumnName, normalizedField, StringComparison.OrdinalIgnoreCase));

            if (dynamicColumn == null)
            {
                throw new InvalidOperationException($"Structured filter usa un campo no permitido: {normalizedField}");
            }

            return new WorkflowStructuredFilterColumnDescriptor(
                ResolveDynamicSqlColumn(dynamicColumn),
                dynamicColumn.DataType?.Trim() ?? "text");
        }

        public string NormalizeStructuredOperator(string? @operator)
        {
            var normalizedOperator = @operator?.Trim();
            if (string.IsNullOrWhiteSpace(normalizedOperator) || !AllowedStructuredOperators.Contains(normalizedOperator))
            {
                throw new InvalidOperationException($"Structured filter usa un operador no valido: {@operator}");
            }

            return normalizedOperator;
        }

        public string BuildSqlLiteral(object? value, string dataType)
        {
            if (IsNumericDataType(dataType))
            {
                return BuildNumericLiteral(value);
            }

            if (IsDateDataType(dataType))
            {
                return BuildDateLiteral(value);
            }

            return BuildTextLiteral(value);
        }

        public string BuildComparableLiteral(object? value, string dataType)
        {
            if (!IsNumericDataType(dataType) && !IsDateDataType(dataType))
            {
                throw new InvalidOperationException($"Structured filter no soporta comparacion para tipo {dataType}.");
            }

            return BuildSqlLiteral(value, dataType);
        }

        public string BuildLikePattern(object? value, string dataType, string prefix, string suffix)
        {
            if (!IsTextDataType(dataType))
            {
                throw new InvalidOperationException("Structured filter LIKE solo aplica a campos texto.");
            }

            var rawValue = value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                throw new InvalidOperationException("Structured filter requiere Value.");
            }

            return prefix + EscapeSqlLiteral(rawValue) + suffix;
        }

        public string? NormalizeLikeSearchTerm(string? value)
        {
            var normalized = value?.Trim();
            if (string.IsNullOrWhiteSpace(normalized) || normalized.Length < LikeSearchMinLength)
            {
                return null;
            }

            return normalized.Length > LikeSearchMaxLength
                ? normalized[..LikeSearchMaxLength]
                : normalized;
        }

        public string? NormalizeAutocompleteSearchTerm(string? value)
        {
            var normalized = value?.Trim();
            if (string.IsNullOrWhiteSpace(normalized) || normalized.Length < AutocompleteSearchMinLength)
            {
                return null;
            }

            return normalized.Length > LikeSearchMaxLength
                ? normalized[..LikeSearchMaxLength]
                : normalized;
        }

        public string EscapeLikeLiteral(string value)
        {
            var escapedWildcards = value
                .Replace(@"\", @"\\", StringComparison.Ordinal)
                .Replace("%", @"\%", StringComparison.Ordinal)
                .Replace("_", @"\_", StringComparison.Ordinal)
                .Replace("[", @"\[", StringComparison.Ordinal)
                .Replace("]", @"\]", StringComparison.Ordinal);

            return EscapeSqlLiteral(escapedWildcards);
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

        private string BuildTextLiteral(object? value)
        {
            var rawValue = value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(rawValue))
            {
                throw new InvalidOperationException("Structured filter requiere Value.");
            }

            return $"'{EscapeSqlLiteral(rawValue)}'";
        }

        private string BuildNumericLiteral(object? value)
        {
            var rawValue = value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(rawValue) ||
                !decimal.TryParse(rawValue, NumberStyles.Number, CultureInfo.InvariantCulture, out var parsedValue))
            {
                throw new InvalidOperationException("Structured filter requiere un valor numerico valido.");
            }

            return parsedValue.ToString(CultureInfo.InvariantCulture);
        }

        private string BuildDateLiteral(object? value)
        {
            var rawValue = value?.ToString()?.Trim();
            if (string.IsNullOrWhiteSpace(rawValue) || !DateTime.TryParse(rawValue, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedDate))
            {
                throw new InvalidOperationException("Structured filter requiere una fecha valida.");
            }

            var formattedDate = parsedDate.TimeOfDay == TimeSpan.Zero
                ? parsedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                : parsedDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            return $"'{formattedDate}'";
        }
    }

    public sealed record WorkflowStructuredFilterColumnDescriptor(string SqlColumn, string DataType);
}
