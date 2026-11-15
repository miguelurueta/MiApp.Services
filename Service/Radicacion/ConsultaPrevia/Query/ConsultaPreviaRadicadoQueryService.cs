using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using System.Globalization;
using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ConsultaPrevia;
using MiApp.Repository.Repositorio.Radicador.ConsultaPrevia.Query;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Estructura;
using MiApp.Services.Service.Radicacion.ConsultaPrevia.Fields;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Query
{
    public sealed class ConsultaPreviaRadicadoQueryService : IConsultaPreviaRadicadoQueryService
    {
        private const int DefaultPageSize = 25;
        private const int MaxPageSize = 100;
        private readonly ISeleccionConsultaPreviaService? _seleccion;
        private readonly IConsultaPreviaRadicadoEstructuraService _estructuraService;
        private readonly IConsultaPreviaRadicadoRepository _repository;
        private readonly ConsultaPreviaRadicadoErrorResponseFactory _errorFactory;
        private readonly IConsultaPreviaRadicadoFieldResolver _fieldResolver;
        private readonly IResolucionDocumentoRadicacionService? _resolucion;
        private readonly ILogger<ConsultaPreviaRadicadoQueryService>? _logger;

        /// <summary>Compone la consulta con estructura, resolución documental y errores compatibles.</summary>
        /// <param name="estructuraService">Metadata y visibilidad de campos de la plantilla.</param>
        /// <param name="repository">Lecturas de documentos en la tabla acreditada.</param>
        /// <param name="errorFactory">Catálogo y proyección segura de errores existentes.</param>
        /// <param name="fieldResolver">Whitelist compartida para columnas y alias canónicos.</param>
        /// <param name="resolucion">Capacidad compartida de SCRUM-491 registrada en la composición real.</param>
        /// <param name="logger">Registro de eventos de fallo correlacionados sin datos documentales.</param>
        /// <param name="seleccion">Opciones y representaciones históricas acreditadas para filtros de selección.</param>
        public ConsultaPreviaRadicadoQueryService(
            IConsultaPreviaRadicadoEstructuraService estructuraService,
            IConsultaPreviaRadicadoRepository repository,
            ConsultaPreviaRadicadoErrorResponseFactory errorFactory,
            IConsultaPreviaRadicadoFieldResolver fieldResolver,
            IResolucionDocumentoRadicacionService? resolucion = null,
            ILogger<ConsultaPreviaRadicadoQueryService>? logger = null,
            ISeleccionConsultaPreviaService? seleccion = null)
        {
            _seleccion = seleccion;
            _estructuraService = estructuraService;
            _repository = repository;
            _errorFactory = errorFactory;
            _fieldResolver = fieldResolver;
            _resolucion = resolucion;
            _logger = logger;
        }

        /// <summary>Consulta documentos y total usando tabla/dirección acreditadas, conservando el contrato AppTable.</summary>
        /// <param name="request">Filtros, búsqueda y paginación de la API existente.</param>
        /// <param name="defaultDbAlias">Alias autenticado que delimita la fuente documental.</param>
        /// <param name="usuarioId">Actor positivo representable por la resolución interna.</param>
        /// <param name="requestId">Correlación HTTP normalizada sin sustituir identificadores válidos.</param>
        /// <param name="cancellationToken">Cancelación observable entre etapas y lecturas compatibles.</param>
        /// <returns>Respuesta AppTable o error catalogado con diagnóstico seguro; cancelación se propaga.</returns>
        public async Task<AppResponses<DynamicUiTableDto>> QueryAsync(
            ConsultaPreviaRadicadoQueryRequestDto request, string defaultDbAlias, long usuarioId,
            string requestId, CancellationToken cancellationToken)
        {
            requestId = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
            var validation = ValidarSolicitudConsultaPrevia(request, defaultDbAlias, usuarioId, requestId);
            if (validation is not null) return validation;
            var elapsed = Stopwatch.StartNew();
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_resolucion is null) throw new InvalidOperationException("Falta la composición documental de Consulta Previa.");
                var diagnostico = new DatabaseOperationDiagnostics();
                var tabla = await _resolucion.ResolverTablaPlantillaRadicacionAsync((int)request.IdPlantilla,
                    defaultDbAlias, (int)usuarioId, requestId, cancellationToken: cancellationToken, diagnostico: diagnostico);
                if (!tabla.success || tabla.data is null)
                {
                    var codigoInterno = tabla.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code;
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<DynamicUiTableDto>(
                        _errorFactory.ResolverCodigoFalloDocumentalConsultaPrevia("query", codigoInterno), "plantilla", requestId,
                        "query", diagnostico.Failed ? new DatabaseOperationDiagnosticException(diagnostico) : null,
                        tabla.meta, _logger, usuarioId, elapsed.ElapsedMilliseconds);
                }
                var normalizedTipo = NormalizeTipo(request.Tipo);
                if (tabla.data.Direccion != (normalizedTipo == "saliente" ? DireccionPlantillaRadicacion.Saliente : DireccionPlantillaRadicacion.Entrante))
                    return _errorFactory.CrearFalloLecturaConsultaPrevia<DynamicUiTableDto>(ConsultaPreviaRadicadoErrorCatalog.QueryTipoInvalido,
                        "tipo", requestId, "query", logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
                var estructura = await _estructuraService.GetEstructuraAsync(request.IdPlantilla, normalizedTipo,
                    defaultDbAlias, usuarioId, requestId, cancellationToken);
                if (!estructura.success) return PropagarFalloEstructuraConsultaPrevia(estructura, requestId, usuarioId, elapsed.ElapsedMilliseconds);
                var campos = _fieldResolver.ResolveAllowedFields(estructura.data.Campos);
                var filtros = await NormalizarFiltrosConsultaPreviaAsync(request.Filtros, campos, requestId,
                    request.IdPlantilla, defaultDbAlias, cancellationToken);
                if (!filtros.success) return Failure<DynamicUiTableDto>(FirstErrorCode(filtros), "filtros", requestId);
                var sort = NormalizeSort(request, campos, requestId);
                if (!sort.success) return Failure<DynamicUiTableDto>(FirstErrorCode(sort), "sort", requestId);
                var query = new ConsultaPreviaRadicadoQuery
                {
                    IdPlantilla = request.IdPlantilla, Tipo = normalizedTipo, PlantillaResuelta = tabla.data,
                    AliasResuelto = defaultDbAlias, Page = request.Page,
                    PageSize = request.PageSize == 0 ? DefaultPageSize : request.PageSize,
                    Search = NormalizeSearch(request.Search), Sort = sort.data, Filtros = filtros.data,
                    SearchFields = BuildGeneralSearchPlan(campos), CamposPermitidos = campos
                };
                var result = await _repository.QueryRadicadosAsync(query, defaultDbAlias, requestId, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                var table = BuildDynamicTable(query, campos, result, usuarioId);
                return new AppResponses<DynamicUiTableDto>
                {
                    success = true, message = result.Rows.Count == 0 ? "Sin resultados" : "OK", data = table, errors = [],
                    meta = new AppMeta { Status = result.Rows.Count == 0 ? "empty" : "ok", RequestId = requestId,
                        Total = result.Total, Page = query.Page, PageSize = query.PageSize, ResponseVersion = "1.0" }
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception causa)
            {
                var codigo = causa is DatabaseOperationDiagnosticException or InvalidOperationException
                    ? ConsultaPreviaRadicadoErrorCatalog.QueryRepositoryError : ConsultaPreviaRadicadoErrorCatalog.QueryUnexpected;
                return _errorFactory.CrearFalloLecturaConsultaPrevia<DynamicUiTableDto>(codigo, "repository", requestId,
                    "query", causa, logger: _logger, usuarioId: usuarioId, duracionMs: elapsed.ElapsedMilliseconds);
            }
        }

        /// <summary>Valida límites y rangos antes de convertir identidades al contrato interno.</summary>
        /// <param name="request">Solicitud recibida o nula.</param>
        /// <param name="defaultDbAlias">Alias autenticado requerido.</param>
        /// <param name="usuarioId">Actor positivo dentro del rango admitido por el resolvedor.</param>
        /// <param name="requestId">Correlación ya normalizada para errores de entrada.</param>
        /// <returns>Nulo para entrada válida o error de validación compatible.</returns>
        private AppResponses<DynamicUiTableDto>? ValidarSolicitudConsultaPrevia(
            ConsultaPreviaRadicadoQueryRequestDto? request,
            string defaultDbAlias,
            long usuarioId,
            string requestId)
        {
            if (request == null)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido, "request", requestId);
            }

            if (request.IdPlantilla is <= 0 or > int.MaxValue)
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

            if (string.IsNullOrWhiteSpace(defaultDbAlias) || usuarioId is <= 0 or > int.MaxValue)
            {
                return Validation(ConsultaPreviaRadicadoErrorCatalog.QueryClaimRequired, "claims", requestId);
            }

            return null;
        }

        /// <summary>Normaliza filtros permitidos y acredita equivalencias de selección antes de consultar documentos.</summary>
        /// <param name="filtros">Filtros HTTP con nombres canónicos, sin columnas físicas.</param>
        /// <param name="campos">Whitelist construida desde metadata backend.</param>
        /// <param name="requestId">Correlación normalizada para validaciones.</param>
        /// <param name="idPlantilla">Plantilla explícita de las opciones consultadas.</param>
        /// <param name="alias">Alias autenticado compartido con la metadata.</param>
        /// <param name="cancellationToken">Cancelación de las lecturas nuevas del catálogo.</param>
        /// <returns>Filtros internos acreditados o validación existente; fallos técnicos conservan su causa.</returns>
        private async Task<AppResponses<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>> NormalizarFiltrosConsultaPreviaAsync(
            IReadOnlyList<ConsultaPreviaRadicadoFiltroDto>? filtros,
            IReadOnlyList<ConsultaPreviaRadicadoCampoPermitido> campos,
            string requestId, long idPlantilla, string alias, CancellationToken cancellationToken)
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

                if (field.EsSeleccion)
                {
                    if (operador != "equals")
                        return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryOperadorInvalido, field.NombreCanonico, requestId);
                    var valor = Convert.ToString(filtro.Valor, CultureInfo.InvariantCulture)?.Trim();
                    if (string.IsNullOrEmpty(valor)) continue;
                    if (_seleccion is null) throw new InvalidOperationException("Falta la composición de selección de Consulta Previa.");
                    var opciones = await _seleccion.ConsultarOpcionesSeleccionConsultaPreviaAsync(idPlantilla,
                        field.NombreCampo.ToUpperInvariant(), alias, cancellationToken);
                    var coincidencias = opciones.Where(o => o.Equivalencias.Any(e => string.Equals(e.Trim(), valor, StringComparison.OrdinalIgnoreCase))).ToArray();
                    if (coincidencias.Length != 1)
                        return Failure<IReadOnlyList<ConsultaPreviaRadicadoFiltroNormalizado>>(ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido, field.NombreCanonico, requestId);
                    result.Add(new ConsultaPreviaRadicadoFiltroNormalizado
                    {
                        NombreCanonico = field.NombreCanonico, Columna = field.Columna, Operador = "equals",
                        Valor = coincidencias[0].Valor, ValoresEquivalentes = coincidencias[0].Equivalencias
                    });
                    continue;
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

        /// <summary>Adapta el catálogo de estructura a query conservando su diagnóstico seguro.</summary>
        /// <param name="source">Respuesta fallida de la dependencia de estructura.</param>
        /// <param name="requestId">Correlación del recorrido actual.</param>
        /// <param name="usuarioId">Actor autenticado del recorrido.</param>
        /// <param name="duracionMs">Duración observada antes de propagar el fallo.</param>
        /// <returns>Error del catálogo de query con causa técnica disponible en metadata.</returns>
        private AppResponses<DynamicUiTableDto> PropagarFalloEstructuraConsultaPrevia<T>(AppResponses<T> source, string requestId, long usuarioId, long duracionMs)
        {
            var code = source.errors?
                .OfType<MiApp.DTOs.DTOs.Errors.AppError>()
                .Select(error => error.Code)
                .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))
                ?? ConsultaPreviaRadicadoErrorCatalog.QueryRequestInvalido;

            var queryCode = code.Contains("_ESTRUCTURA_", StringComparison.OrdinalIgnoreCase)
                ? code.Replace("_ESTRUCTURA_", "_QUERY_", StringComparison.OrdinalIgnoreCase)
                : code;

            return _errorFactory.CrearFalloLecturaConsultaPrevia<DynamicUiTableDto>(queryCode, "estructura", requestId, "query",
                _errorFactory.ObtenerDiagnosticoLecturaConsultaPrevia(source), metaOrigen: source.meta, logger: _logger, usuarioId: usuarioId, duracionMs: duracionMs);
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
