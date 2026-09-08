using System.Globalization;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Query;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Query
{
    public sealed class ConsultaPreviaRadicadoQueryService : IConsultaPreviaRadicadoQueryService
    {
        private const int DefaultPageSize = 25;
        private const int MaxPageSize = 100;
        private static readonly Regex SafeColumnRegex = new(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled);

        private static readonly IReadOnlyDictionary<string, string> FixedColumns =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["radicado"] = "r.Consecutivo_Rad",
                ["codigoBarras"] = "r.Consecutivo_CodBarra",
                ["fechaRadicacion"] = "r.Fecha_Radicado",
                ["remitente"] = "r.Remitente_Cor",
                ["destinatario"] = "r.Destinatario_Cor",
                ["cargoDestinatario"] = "r.CARGO_DESTINATARIO",
                ["areaDestinatario"] = "r.Area_remit_dest_interno",
                ["asunto"] = "r.Asunto",
                ["expedienteRelacionado"] = "r.Expediente",
                ["descripcionTramite"] = "r.Descripcion_Documento",
                ["idRadicado"] = "r.id_Radicado",
                ["idPlantilla"] = "r.System_Plantilla_Radicado_id_Plantilla",
                ["tipo"] = "r.TipoRadicado"
            };

        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoRepository _repository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;

        public ConsultaPreviaRadicadoQueryService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory)
        {
            _estructuraService = estructuraService;
            _repository = repository;
            _errorFactory = errorFactory;
        }

        public async Task<AppResponses<DynamicUiTableDto>> QueryAsync(
            ConsultaPreviaRadicadoQueryRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken)
        {
            var validation = ValidateQueryRequest(request, defaultDbAlias, usuarioId, requestId);
            if (validation != null)
            {
                return validation;
            }

            var normalizedTipo = NormalizeTipo(request.Tipo);
            var estructura = await _estructuraService.GetEstructuraAsync(
                request.IdPlantilla,
                normalizedTipo,
                defaultDbAlias,
                usuarioId,
                requestId,
                cancellationToken);

            if (!estructura.success)
            {
                return FromFailure(estructura, requestId);
            }

            var campos = BuildAllowedFields(estructura.data.Campos);
            var filtros = NormalizeFiltros(request.Filtros, campos, requestId);
            if (!filtros.success)
            {
                return Failure<DynamicUiTableDto>(FirstErrorCode(filtros), "filtros", requestId);
            }

            var sort = NormalizeSort(request, campos, requestId);
            if (!sort.success)
            {
                return Failure<DynamicUiTableDto>(FirstErrorCode(sort), "sort", requestId);
            }

            try
            {
                var query = new ConsultaPreviaRadicadoQuery
                {
                    IdPlantilla = request.IdPlantilla,
                    Tipo = normalizedTipo,
                    Page = request.Page,
                    PageSize = request.PageSize == 0 ? DefaultPageSize : request.PageSize,
                    Search = NormalizeSearch(request.Search),
                    Sort = sort.data,
                    Filtros = filtros.data,
                    SearchFields = BuildGeneralSearchPlan(campos),
                    CamposPermitidos = campos
                };

                var result = await _repository.QueryRadicadosAsync(query, defaultDbAlias, requestId, cancellationToken);
                var table = BuildDynamicTable(query, campos, result, usuarioId);

                return new AppResponses<DynamicUiTableDto>
                {
                    success = true,
                    message = result.Rows.Count == 0 ? "Sin resultados" : "OK",
                    data = table,
                    errors = [],
                    meta = new AppMeta
                    {
                        Status = result.Rows.Count == 0 ? "empty" : "ok",
                        RequestId = requestId,
                        Total = result.Total,
                        Page = query.Page,
                        PageSize = query.PageSize,
                        ResponseVersion = "1.0"
                    }
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException ex)
            {
                return _errorFactory.FromDescriptor<DynamicUiTableDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.QueryRepositoryError),
                    "repository",
                    requestId,
                    ex.Message);
            }
            catch (Exception ex)
            {
                return _errorFactory.FromDescriptor<DynamicUiTableDto>(
                    ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.QueryUnexpected),
                    "unexpected",
                    requestId,
                    ex.Message);
            }
        }

        private AppResponses<DynamicUiTableDto>? ValidateQueryRequest(
            ConsultaPreviaRadicadoQueryRequestDto? request,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (request == null)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido, "request", requestId);
            }

            if (request.IdPlantilla <= 0)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryIdPlantillaInvalido, "idPlantilla", requestId);
            }

            if (NormalizeTipo(request.Tipo) is not ("entrante" or "saliente"))
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryTipoInvalido, "tipo", requestId);
            }

            if (request.Page < 1)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido, "page", requestId);
            }

            var pageSize = request.PageSize == 0 ? DefaultPageSize : request.PageSize;
            if (pageSize < 1 || pageSize > ResolveMaxPageSize(request.Limits))
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryPageSizeInvalido, "pageSize", requestId);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId <= 0)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryClaimRequired, "claims", requestId);
            }

            return null;
        }

        private AppResponses<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>> NormalizeFiltros(
            IReadOnlyList<ConsultaPreviaRadicadoFiltroDto>? filtros,
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos,
            string requestId)
        {
            var result = new List<ConsultaPreviaRadicadoFiltroNormalizado>();
            foreach (var filtro in filtros ?? [])
            {
                var field = FindCampo(campos, filtro.NombreCanonico);
                if (field == null)
                {
                    return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryCampoNoPermitido, "nombreCanonico", requestId);
                }

                if (!field.Visible || !field.Consultable || !field.Filterable)
                {
                    return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryCampoNoVisible, filtro.NombreCanonico, requestId);
                }

                var operador = (filtro.Operador ?? string.Empty).Trim().ToLowerInvariant();
                if (operador is not ("contains" or "equals" or "range"))
                {
                    return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryOperadorInvalido, filtro.NombreCanonico, requestId);
                }

                if (operador == "range")
                {
                    if (!TryParseRange(filtro, out var desde, out var hasta) || desde > hasta)
                    {
                        return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryFechaInvalida, filtro.NombreCanonico, requestId);
                    }

                    result.Add(new ConsultaPreviaRadicadoFiltroNormalizado
                    {
                        NombreCanonico = field.NombreCanonico,
                        Columna = field.Columna,
                        Operador = operador,
                        ValorDesde = desde,
                        ValorHasta = hasta.TimeOfDay == TimeSpan.Zero
                            ? hasta.Date.AddDays(1).AddTicks(-1)
                            : hasta
                    });
                    continue;
                }

                if (filtro.Valor == null || string.IsNullOrWhiteSpace(Convert.ToString(filtro.Valor, CultureInfo.InvariantCulture)))
                {
                    continue;
                }

                result.Add(new ConsultaPreviaRadicadoFiltroNormalizado
                {
                    NombreCanonico = field.NombreCanonico,
                    Columna = field.Columna,
                    Operador = operador,
                    Valor = Convert.ToString(filtro.Valor, CultureInfo.InvariantCulture)!.Trim()
                });
            }

            return Success<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(result);
        }

        private AppResponses<ConsultaPreviaRadicadoSortNormalizado> NormalizeSort(
            ConsultaPreviaRadicadoQueryRequestDto request,
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos,
            string requestId)
        {
            var sortField = request.Sort?.NombreCanonico ?? request.SortField ?? "radicado";
            var direction = request.Sort?.Direction ?? request.SortDir ?? "desc";
            var field = FindCampo(campos, sortField);
            if (field == null || !field.Visible || !field.Sortable)
            {
                return Failure<ConsultaPreviaRadicadoSortNormalizado>(ConsultaPreviaRadicadoErrorCatalog.QuerySortInvalido, "sort", requestId);
            }

            var normalizedDirection = direction.Trim().Equals("asc", StringComparison.OrdinalIgnoreCase)
                ? "ASC"
                : direction.Trim().Equals("desc", StringComparison.OrdinalIgnoreCase)
                    ? "DESC"
                    : string.Empty;

            if (string.IsNullOrWhiteSpace(normalizedDirection))
            {
                return Failure<ConsultaPreviaRadicadoSortNormalizado>(ConsultaPreviaRadicadoErrorCatalog.QuerySortInvalido, "sortDir", requestId);
            }

            return Success(new ConsultaPreviaRadicadoSortNormalizado
            {
                NombreCanonico = field.NombreCanonico,
                Columna = field.Columna,
                Direction = normalizedDirection
            });
        }

        private static IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> BuildAllowedFields(
            IReadOnlyList<ConsultaPreviaRadicadoCampoDto> campos)
        {
            return campos
                .Select(MapCampoPermitido)
                .Where(c => !string.IsNullOrWhiteSpace(c.Columna))
                .GroupBy(c => c.NombreCanonico, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.Orden)
                .ToArray();
        }

        private static ConsultaPreviaRadicadoCampoPermitido MapCampoPermitido(ConsultaPreviaRadicadoCampoDto campo)
        {
            var column = FixedColumns.TryGetValue(campo.NombreCanonico, out var fixedColumn)
                ? fixedColumn
                : SafeColumnRegex.IsMatch(campo.NombreCampo ?? string.Empty)
                    ? $"r.{campo.NombreCampo.Trim()}"
                    : string.Empty;

            return new ConsultaPreviaRadicadoCampoPermitido
            {
                NombreCampo = campo.NombreCampo,
                NombreCanonico = campo.NombreCanonico,
                Columna = column,
                Etiqueta = campo.Etiqueta,
                TipoDato = campo.TipoDato,
                Orden = campo.Orden,
                Visible = campo.Visible,
                Consultable = campo.Visible,
                Sortable = campo.Visible,
                Filterable = campo.Visible,
                EsFijo = campo.EsFijo,
                Origen = campo.Origen
            };
        }

        private static IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> BuildGeneralSearchPlan(
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos)
        {
            return campos
                .Where(c => c.Visible && c.Consultable && c.Filterable)
                .Where(c => !string.Equals(c.NombreCanonico, "acciones", StringComparison.OrdinalIgnoreCase))
                .Where(c => !string.Equals(c.TipoDato, "date", StringComparison.OrdinalIgnoreCase))
                .Where(c => !string.Equals(c.TipoDato, "datetime", StringComparison.OrdinalIgnoreCase))
                .Where(c => !string.IsNullOrWhiteSpace(c.Columna))
                .GroupBy(c => c.Columna, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(c => c.Orden)
                .ToArray();
        }

        private static DynamicUiTableDto BuildDynamicTable(
            ConsultaPreviaRadicadoQuery query,
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos,
            ConsultaPreviaRadicadoQueryResult result,
            long usuarioId)
        {
            return new DynamicUiTableDto
            {
                TableId = "consultaPreviaRadicados",
                Title = "Consulta previa de radicados",
                Columns = BuildUiColumns(campos),
                Rows = result.Rows.Select(row => new UiRowDto
                {
                    Id = row.Id,
                    Values = row.Values,
                    Meta = row.Meta
                }).ToList(),
                ToolbarActions = [],
                BulkActions = [],
                RowActions = [],
                CellActions = BuildCellActions(),
                MenuActions = BuildMenuActions(),
                UserClaims = [$"usuarioid:{usuarioId}"],
                Pagination = new PaginationDto
                {
                    Page = query.Page,
                    PageSize = query.PageSize,
                    Total = result.Total
                },
                Sorting = new SortingDto
                {
                    SortField = query.Sort.NombreCanonico,
                    SortDir = query.Sort.Direction
                }
            };
        }

        private static List<UiColumnDto> BuildUiColumns(IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos)
        {
            var columns = campos
                .Where(c => c.Visible && c.Consultable)
                .OrderBy(c => c.Orden)
                .Select(c => new UiColumnDto
                {
                    Key = c.NombreCanonico,
                    ColumnName = c.NombreCanonico,
                    DataIndex = c.NombreCanonico,
                    HeaderName = c.Etiqueta,
                    Title = c.Etiqueta,
                    DataType = c.TipoDato,
                    RenderType = c.TipoDato == "date" ? "grid_datetime" : "grid_text",
                    Visible = true,
                    Sortable = c.Sortable,
                    Filterable = c.Filterable,
                    FilterType = c.TipoDato == "date" ? "date" : "text",
                    AgGridFilterType = c.TipoDato == "date" ? "agDateColumnFilter" : "agTextColumnFilter",
                    Order = c.Orden,
                    Width = c.TipoDato == "date" ? 160 : 180
                })
                .ToList();

            columns.Add(new UiColumnDto
            {
                Key = "acciones",
                ColumnName = "acciones",
                DataIndex = "acciones",
                HeaderName = "Acciones",
                Title = "Acciones",
                DataType = "custom",
                RenderType = "grid_actions",
                Visible = true,
                Sortable = false,
                Filterable = false,
                FilterType = "none",
                AgGridFilterType = "none",
                Pinned = "right",
                LockPinned = true,
                IsActionColumn = true,
                Order = 10_000,
                Width = 96
            });

            return columns;
        }

        private static List<UiCellActionDto> BuildCellActions() =>
        [
            new UiCellActionDto
            {
                ColumnKey = "acciones",
                Action = new UiActionDto
                {
                    ActionId = "acciones_consulta_previa",
                    Label = "Acciones",
                    Placement = "row",
                    Presentation = "icon_button",
                    Behavior = "client_event",
                    Icon = "more_horizontal",
                    Request = BuildActionRequest(),
                    BehaviorConfig = new Dictionary<string, object?>
                    {
                        ["menuItems"] = new[]
                        {
                            "detalle_radicado",
                            "copiar_datos_radicado",
                            "anexar_expediente",
                            "relacionar_radicado"
                        }
                    }
                }
            }
        ];

        private static List<UiActionDto> BuildMenuActions() =>
        [
            MenuAction("detalle_radicado", "Detalle radicado"),
            MenuAction("copiar_datos_radicado", "Copiar datos del radicado"),
            MenuAction("anexar_expediente", "Anexar a expediente"),
            MenuAction("relacionar_radicado", "Relacionar al radicado")
        ];

        private static UiActionDto MenuAction(string actionId, string label) => new()
        {
            ActionId = actionId,
            Label = label,
            Placement = "row",
            Presentation = "menu_item",
            Behavior = "client_event",
            Request = BuildActionRequest()
        };

        private static DynamicUiActionRequestDto BuildActionRequest() => new()
        {
            RowIdField = "idRadicado",
            PayloadFields = new Dictionary<string, string>
            {
                ["idRadicado"] = "idRadicado",
                ["radicado"] = "radicado",
                ["idPlantilla"] = "idPlantilla",
                ["tipo"] = "tipo",
                ["codigoBarras"] = "codigoBarras"
            }
        };

        private AppResponses<DynamicUiTableDto> Validation(string code, string field, string requestId)
        {
            return _errorFactory.Validation<DynamicUiTableDto>(code, field, requestId);
        }

        private AppResponses<DynamicUiTableDto> FromFailure<T>(AppResponses<T> source, string requestId)
        {
            var code = source.errors?
                .OfType<MiApp.DTOs.DTOs.Errors.AppError>()
                .Select(error => error.Code)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                ?? ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido;

            var queryCode = code.Contains("_ESTRUCTURA_", StringComparison.OrdinalIgnoreCase)
                ? code.Replace("_ESTRUCTURA_", "_QUERY_", StringComparison.OrdinalIgnoreCase)
                : code;

            return _errorFactory.Validation<DynamicUiTableDto>(queryCode, "estructura", requestId);
        }

        private AppResponses<T> Failure<T>(string code, string field, string requestId)
        {
            return _errorFactory.Validation<T>(code, field, requestId);
        }

        private static string FirstErrorCode<T>(AppResponses<T> response)
        {
            return response.errors?
                .OfType<MiApp.DTOs.DTOs.Errors.AppError>()
                .Select(error => error.Code)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                ?? ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido;
        }

        private static AppResponses<T> Success<T>(T data) => new()
        {
            success = true,
            message = "OK",
            data = data,
            errors = []
        };

        private static ConsultaPreviaRadicadoCampoPermitido? FindCampo(
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos,
            string? nombreCanonico)
        {
            return campos.FirstOrDefault(c => string.Equals(c.NombreCanonico, nombreCanonico?.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        private static bool TryParseRange(
            ConsultaPreviaRadicadoFiltroDto filtro,
            out DateTime desde,
            out DateTime hasta)
        {
            var desdeOk = DateTime.TryParse(filtro.ValorDesde, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out desde);
            var hastaOk = DateTime.TryParse(filtro.ValorHasta, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out hasta);

            return desdeOk && hastaOk;
        }

        private static int ResolveMaxPageSize(ConsultaPreviaRadicadoQueryLimitsDto? limits)
        {
            return limits?.MaxPageSize is > 0 and <= 500 ? limits.MaxPageSize : MaxPageSize;
        }

        private static string NormalizeTipo(string? tipo)
        {
            return (tipo ?? string.Empty).Trim().ToLowerInvariant();
        }

        private static string NormalizeSearch(string? search)
        {
            var normalized = (search ?? string.Empty).Trim();
            return normalized.Length <= 100 ? normalized : normalized[..100];
        }
    }
}
