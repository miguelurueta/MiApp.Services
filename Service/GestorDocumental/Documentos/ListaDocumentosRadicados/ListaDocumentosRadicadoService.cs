using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Services.Service.GestorDocumental.ContextoDocumental;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados
{
    public interface IListaDocumentosRadicadoService
    {
        Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias);

        Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultWorkflowDbAlias,
            string requestId,
            CancellationToken cancellationToken,
            string? usuarioLogin = null,
            int? usuarioRadicadorId = null);

        Task<AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>> EjecutaAccionListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeActionRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    public sealed class ListaDocumentosRadicadoService : IListaDocumentosRadicadoService
    {
        private readonly IListaDocumentosRadicadosRepository _repository;
        private readonly IContextoDocumentalRadicadoService _contextService;
        private readonly ILogger<ListaDocumentosRadicadoService> _logger;
        private readonly IHttpContextAccessor? _httpContextAccessor;

        /// <summary>Coordina lectura y menú, conservando acceso al contexto HTTP únicamente para correlación.</summary>
        /// <param name="repository">Lector parametrizado del ámbito documental autorizado.</param>
        /// <param name="logger">Registro de eventos controlados sin excepciones o datos documentales.</param>
        /// <param name="contextService">Resolución y autorización del contexto.</param>
        /// <param name="httpContextAccessor">Contexto de petición para correlacionar la acción histórica; opcional para compatibilidad de construcción.</param>
        public ListaDocumentosRadicadoService(
            IListaDocumentosRadicadosRepository repository,
            ILogger<ListaDocumentosRadicadoService> logger,
            IContextoDocumentalRadicadoService contextService,
            IHttpContextAccessor? httpContextAccessor = null)
        {
            _repository = repository;
            _contextService = contextService;
            _logger = logger;
            _httpContextAccessor = httpContextAccessor;
        }

        public async Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (req != null && string.IsNullOrWhiteSpace(req.ResolutionSource))
                req.ResolutionSource = ContextoDocumentalResolutionSource.Radicacion.ToString();
            return await SolicitaListaDocumentosRadicadosTreeAsync(
                    req, idUsuarioGestion, defaultDbAlias, null, Guid.NewGuid().ToString("N"), CancellationToken.None)
                .ConfigureAwait(false);
        }

        /// <summary>Consulta documentos del contexto acreditado y proyecta su menú sin ejecutar operaciones de otros módulos.</summary>
        /// <param name="req">Filtros, modo y versión de presentación solicitados; su contexto se acredita por servidor.</param>
        /// <param name="idUsuarioGestion">Identidad autenticada de Gestión utilizada para resolver acceso.</param>
        /// <param name="defaultDbAlias">Alias de conexión acreditado desde el contexto autenticado.</param>
        /// <param name="defaultWorkflowDbAlias">Alias Workflow cuando el origen lo requiere.</param>
        /// <param name="requestId">Correlación de la petición y de la respuesta.</param>
        /// <param name="cancellationToken">Cancelación de la lectura de contexto y documentos.</param>
        /// <param name="usuarioLogin">Login acreditado para validar relaciones del documento.</param>
        /// <param name="usuarioRadicadorId">Identidad radicadora acreditada cuando aplica.</param>
        /// <returns>Resultado compatible de tabla o filas; los errores mantienen su contrato sin ejecutar escrituras.</returns>
        public async Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultWorkflowDbAlias,
            string requestId,
            CancellationToken cancellationToken,
            string? usuarioLogin = null,
            int? usuarioRadicadorId = null)
        {
            var reloj = Stopwatch.StartNew();
            var etapa = "validate";
            try
            {
                if (req is not null)
                {
                    req.SourceModule = ContextoDocumentalPolicyCatalog.ConsultaSourceModule;
                    req.DocumentRelationScope = ContextoDocumentalPolicyCatalog.DocumentsOnlyScope;
                }
                var validationError = ValidarYNormalizarSolicitudConsulta(req, idUsuarioGestion, defaultDbAlias);
                if (validationError != null)
                {
                    DiagnosticoListadoDocumental.CompletarFallo(validationError, requestId, "validate");
                    return validationError;
                }

                etapa = "context";
                var contextError = await RevalidarContextoListadoAsync(
                    req, idUsuarioGestion, defaultDbAlias, defaultWorkflowDbAlias, requestId, cancellationToken,
                    usuarioLogin, usuarioRadicadorId)
                    .ConfigureAwait(false);
                if (contextError != null)
                {
                    if (contextError.meta?.Metadata is null)
                        DiagnosticoListadoDocumental.CompletarFallo(contextError, requestId, "context");
                    DiagnosticoListadoDocumental.RegistrarFallo(_logger, contextError, idUsuarioGestion, reloj.ElapsedMilliseconds,
                        "GD_LISTA_DOCUMENTOS_VALIDATION");
                    return contextError;
                }

                etapa = "read-rows";
                var repoResult = await _repository.SolicitaDocumentosRelacionadosAsync(req, defaultDbAlias);
                if (!repoResult.success)
                {
                    var fallo = new AppResponses<object>
                    {
                        success = false, message = repoResult.message, data = null!,
                        meta = repoResult.meta, errors = repoResult.errors
                    };
                    DiagnosticoListadoDocumental.PropagarFalloRepositorio(fallo, repoResult, requestId);
                    DiagnosticoListadoDocumental.RegistrarFallo(_logger, fallo, idUsuarioGestion, reloj.ElapsedMilliseconds,
                        "GD_LISTA_DOCUMENTOS_QUERY_ERROR");
                    return fallo;
                }

                req.SourceModule = ContextoDocumentalPolicyCatalog.ConsultaSourceModule;

                var totalRecords = repoResult.data?.TotalRecords ?? 0;
                var rows = ProyectarFilasDocumentales(repoResult.data?.Rows, req.ViewMode, req.NombreGabinete, req.SourceModule);
                ContratoMenuDocumental.AgregarContextoDocumental(req, rows);

                if (string.Equals(req.ViewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(req.ParentRowId))
                {
                    rows = [];
                }

                totalRecords = Math.Max(totalRecords, rows.Count);
                object payload;
                if (req.IncludeConfig)
                {
                    payload = ConstruirTablaDocumental(req, rows, totalRecords, false);
                }
                else
                {
                    payload = new DynamicUiRowsOnlyDto
                    {
                        TableId = string.IsNullOrWhiteSpace(req.TableId) ? "InboxListaDocumentosRadicado" : req.TableId,
                        Rows = rows,
                        Pagination = (req.EnablePagination ?? true)
                            ? new PaginationDto
                            {
                                Page = req.Page <= 0 ? 1 : req.Page,
                                PageSize = req.PageSize <= 0 ? 25 : req.PageSize,
                                Total = totalRecords
                            }
                            : null
                    };
                }

                _logger.LogInformation(
                    "Listado documental completado requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} metaStatus={MetaStatus} durationMs={DurationMs} rowCount={RowCount}",
                    requestId, idUsuarioGestion, "complete", "ConsultarListadoDocumental", "success", reloj.ElapsedMilliseconds, rows.Count);

                var metadata = new AppMeta
                {
                    Status = "success", Total = totalRecords,
                    Page = req.Page <= 0 ? 1 : req.Page,
                    PageSize = req.PageSize <= 0 ? 25 : req.PageSize
                };
                ContratoMenuDocumental.CompletarVersionRespuesta(metadata, req, requestId);

                return new AppResponses<object>
                {
                    success = true,
                    message = rows.Count == 0 ? "Sin resultados" : "OK",
                    data = payload,
                    meta = metadata,
                    errors = []
                };
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                var fallo = Error("GD_LISTA_DOCUMENTOS_QUERY_ERROR", "Error consultando lista de documentos radicados");
                DiagnosticoListadoDocumental.CompletarFallo(fallo, requestId, etapa, ex);
                DiagnosticoListadoDocumental.RegistrarFallo(_logger, fallo, idUsuarioGestion, reloj.ElapsedMilliseconds,
                    "GD_LISTA_DOCUMENTOS_QUERY_ERROR");
                return fallo;
            }
        }

        /// <summary>Resuelve apertura existente y rechaza acciones que requieren su módulo propio, sin simular altas.</summary>
        /// <param name="req">Acción y referencias documentales recibidas.</param>
        /// <param name="idUsuarioGestion">Identidad de Gestión autenticada.</param>
        /// <param name="defaultDbAlias">Alias acreditado de la conexión documental.</param>
        /// <returns>Resolución de visualización o error de validación; no ejecuta borrado, carga ni acciones nuevas de módulo.</returns>
        public Task<AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>> EjecutaAccionListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeActionRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            var requestId = _httpContextAccessor?.HttpContext?.TraceIdentifier ?? "unavailable";
            try
            {
                if (req == null)
                {
                    return Task.FromResult(ValidationAction("request", "Request requerido"));
                }

                if (idUsuarioGestion <= 0)
                {
                    return Task.FromResult(ValidationAction("usuarioid", "IdUsuarioGestion invalido"));
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Task.FromResult(ValidationAction("defaulalias", "DefaultDbAlias requerido"));
                }

                if (string.IsNullOrWhiteSpace(req.ActionId))
                {
                    return Task.FromResult(ValidationAction("ActionId", "ActionId requerido"));
                }

                var actionId = req.ActionId.Trim().ToLowerInvariant();
                return actionId switch
                {
                    "ver_documento" => Task.FromResult(ResolveViewAction(req)),
                    "agregar_item" => Task.FromResult(ValidationAction("ActionId", "Agregar no está disponible en este listado")),
                    "eliminar_item" => Task.FromResult(ValidationAction("ActionId", "La eliminacion debe invocarse mediante el endpoint DELETE de documento")),
                    _ => Task.FromResult(ValidationAction("ActionId", "La acción solicitada no está soportada."))
                };
            }
            catch (Exception ex)
            {
                var fallo = new AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>
                {
                    success = false,
                    message = "Error ejecutando accion",
                    data = null,
                    meta = ErrorMeta("error"),
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Code = "GD_LISTA_DOCUMENTOS_ACTION_ERROR",
                            Field = "action",
                            Message = "Error ejecutando accion",
                            UserMessage = "No fue posible procesar la accion solicitada"
                        }
                    ]
                };
                DiagnosticoListadoDocumental.CompletarFallo(fallo, requestId, "action", ex);
                DiagnosticoListadoDocumental.RegistrarFallo(_logger, fallo, idUsuarioGestion, 0, "GD_LISTA_DOCUMENTOS_ACTION_ERROR");
                return Task.FromResult(fallo);
            }
        }

        private static bool IsSupportedViewMode(string? viewMode)
        {
            return string.Equals(viewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)
                || string.Equals(viewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Resuelve referencias persistidas y fija el alcance técnico antes de consultar documentos.</summary>
        /// <param name="req">Solicitud con referencias del origen seleccionado.</param>
        /// <param name="idUsuarioGestion">Actor autenticado de Gestión.</param>
        /// <param name="defaultDbAlias">Alias documental acreditado.</param>
        /// <param name="defaultWorkflowDbAlias">Alias Workflow cuando corresponde.</param>
        /// <param name="requestId">Correlación de la ejecución.</param>
        /// <param name="cancellationToken">Cancelación de las lecturas.</param>
        /// <param name="usuarioLogin">Login autenticado para los controles existentes.</param>
        /// <param name="usuarioRadicadorId">Identidad RA acreditada cuando corresponde.</param>
        /// <returns>Error compatible si no se resuelve el contexto, o null tras fijar el alcance.</returns>
        private async Task<AppResponses<object>?> RevalidarContextoListadoAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias,
            string? defaultWorkflowDbAlias,
            string requestId,
            CancellationToken cancellationToken,
            string? usuarioLogin,
            int? usuarioRadicadorId)
        {
            var result = await _contextService.ResolveAsync(new ContextoDocumentalRequest(
                req.Radicado, req.SourceModule, req.ResolutionSource, req.Tipo,
                req.IdRutaWorkflow, req.IdTareaWorkflow, idUsuarioGestion, defaultDbAlias,
                defaultWorkflowDbAlias, requestId, usuarioLogin, usuarioRadicadorId, null,
                ReferenciasListadoDocumental.CrearReferenciaOrigen(req)), cancellationToken).ConfigureAwait(false);
            if (!result.Success || result.Data is null)
            {
                var fallo = Validation("ResolutionSource", "No fue posible resolver un contexto documental valido");
                DiagnosticoListadoDocumental.CompletarFallo(fallo, requestId, "context", result.Causa);
                return fallo;
            }

            ReferenciasListadoDocumental.AplicarContextoResuelto(req, result.Data);

            return null;
        }

        /// <summary>Valida contexto de consulta, versión del menú y filtros de presentación antes de acceder a datos.</summary>
        /// <param name="req">Petición que se normaliza sin ampliar sus permisos.</param>
        /// <param name="idUsuarioGestion">Actor autenticado de Gestión.</param>
        /// <param name="defaultDbAlias">Alias de datos acreditado.</param>
        /// <returns>Error compatible si la entrada es inválida; null cuando puede continuar la resolución.</returns>
        private static AppResponses<object>? ValidarYNormalizarSolicitudConsulta(
            ListaDocumentosRadicadosTreeQueryRequestDto? req,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (req == null)
            {
                return Validation("request", "Request requerido");
            }

            if (idUsuarioGestion <= 0)
            {
                return Validation("usuarioid", "IdUsuarioGestion invalido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaulalias", "DefaultDbAlias requerido");
            }

            if (req.DocumentActionsVersion is not (null or 1 or 2))
                return Validation("DocumentActionsVersion", "La versión de acciones solicitada no está soportada.");

            ReferenciasListadoDocumental.LimpiarAmbitoResuelto(req);
            req.ViewMode = req.ViewMode?.Trim() ?? string.Empty;
            req.NombreGabinete = req.NombreGabinete?.Trim() ?? string.Empty;
            req.CampoRadicado = req.CampoRadicado?.Trim() ?? string.Empty;
            req.Radicado = req.Radicado?.Trim() ?? string.Empty;
            req.ResolutionSource = req.ResolutionSource?.Trim() ?? string.Empty;
            req.Tipo = string.IsNullOrWhiteSpace(req.Tipo) ? null : req.Tipo.Trim();
            req.TableId = req.TableId?.Trim() ?? string.Empty;
            req.SourceModule = string.IsNullOrWhiteSpace(req.SourceModule)
                ? ContextoDocumentalPolicyCatalog.ConsultaSourceModule
                : req.SourceModule.Trim();
            req.DocumentRelationScope = string.IsNullOrWhiteSpace(req.DocumentRelationScope)
                ? "documentsOnly"
                : req.DocumentRelationScope.Trim();

            if (!IsSupportedViewMode(req.ViewMode))
            {
                return Validation("ViewMode", "ViewMode invalido. Valores permitidos: hierarchical, flatDocuments");
            }

            if (req.Page <= 0)
            {
                return Validation("Page", "Page invalido");
            }

            if (req.PageSize <= 0)
            {
                return Validation("PageSize", "PageSize invalido");
            }

            if (req.StructuredFilters == null)
            {
                return Validation("StructuredFilters", "StructuredFilters requerido");
            }

            if (!ReferenciasListadoDocumental.EsOrigenPorDocumento(req.ResolutionSource) && string.IsNullOrWhiteSpace(req.Radicado))
            {
                return Validation("Radicado", "Radicado requerido");
            }

            if (!ReferenciasListadoDocumental.EsSolicitudDeOrigenValida(req))
                return Validation("ResolutionSource", "ResolutionSource requerido o invalido");

            if (!string.Equals(req.SourceModule, ContextoDocumentalPolicyCatalog.ConsultaSourceModule,
                    StringComparison.OrdinalIgnoreCase))
                return Validation("SourceModule", "SourceModule invalido");

            if (!string.Equals(req.DocumentRelationScope, ContextoDocumentalPolicyCatalog.DocumentsOnlyScope,
                    StringComparison.OrdinalIgnoreCase))
            {
                return Validation("DocumentRelationScope", "DocumentRelationScope invalido");
            }

            return null;
        }

        /// <summary>Proyecta filas autorizadas conservando origen e identidad aunque eliminar esté denegado.</summary>
        /// <param name="data">Documentos devueltos por el repositorio en el contexto autorizado.</param>
        /// <param name="viewMode">Presentación plana o jerárquica solicitada.</param>
        /// <param name="nombreGabinete">Gabinete canónico resuelto.</param>
        /// <param name="sourceModule">Origen acreditado del documento.</param>
        /// <param name="deleteCapabilities">Decisiones existentes de eliminación por documento; ausencia conserva false.</param>
        /// <returns>Filas con aliases compatibles, identidad y origen independientes del permiso de borrado.</returns>
        internal static List<UiRowDto> ProyectarFilasDocumentales(
            IEnumerable<ListaDocumentosRadicadosLegacyRowDto>? data,
            string viewMode,
            string? nombreGabinete,
            string? sourceModule,
            IReadOnlyDictionary<long, bool>? deleteCapabilities = null)
        {
            var rows = new List<UiRowDto>();
            var gabinete = nombreGabinete?.Trim() ?? string.Empty;
            var source = sourceModule?.Trim() ?? string.Empty;
            foreach (var row in data ?? [])
            {
                var rowId = $"doc-{row.ID}";
                var canDelete = deleteCapabilities?.TryGetValue(row.ID, out var allowed) == true && allowed;
                rows.Add(new UiRowDto
                {
                    Id = rowId,
                    Values = new Dictionary<string, object?>
                    {
                        ["ID"] = row.ID,
                        ["DBT"] = row.DBT,
                        ["PAG"] = row.PAG,
                        ["TIPODOCUMENTO"] = ResolveDocumentLabel(row.TIPODOCUMENTO, row.ID),
                        ["ESTADO_FIRMA_DIGITAL"] = row.ESTADO_FIRMA_DIGITAL,
                        ["ENLASE"] = row.ENLASE,
                        ["NOMBRE_GABINETE"] = gabinete,
                        ["ID_ALMACEN"] = row.ID,
                        ["SOURCE_MODULE"] = source
                    },
                    Meta = new Dictionary<string, object?>
                    {
                        ["NodeType"] = "documento",
                        ["ParentId"] = string.Equals(viewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase) ? null : "root",
                        ["HasChildren"] = false,
                        ["CanAddChild"] = false,
                        ["CanDelete"] = canDelete,
                        ["DocumentId"] = row.ID,
                        ["IdAlmacen"] = row.ID,
                        ["NombreGabinete"] = gabinete,
                        ["SourceModule"] = source
                    }
                });
            }

            return rows;
        }

        /// <summary>Construye la tabla compatible y aplica el menú solicitado sin anunciar carga simulada.</summary>
        /// <param name="req">Solicitud normalizada con contexto y versión del menú.</param>
        /// <param name="rows">Filas documentales ya autorizadas.</param>
        /// <param name="totalRecords">Total de la consulta dentro del mismo ámbito.</param>
        /// <param name="deleteActionsAvailable">Disponibilidad histórica del descriptor de borrado.</param>
        /// <param name="addActionsAvailable">Parámetro interno conservado por compatibilidad; se fuerza a false.</param>
        /// <returns>Tabla plana o jerárquica con presentación y menú de la versión solicitada.</returns>
        internal static DynamicUiTableDto ConstruirTablaDocumental(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            List<UiRowDto> rows,
            int totalRecords,
            bool deleteActionsAvailable,
            bool addActionsAvailable = false)
        {
            // El contrato conserva el parámetro interno, pero nunca anuncia un alta simulada.
            addActionsAvailable = false;
            var enablePagination = req.EnablePagination ?? true;
            var enableColumnFilters = req.EnableColumnFilters ?? true;
            var tabla = string.Equals(req.ViewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase)
                ? BuildFlatDocumentsTable(req, rows, totalRecords, enablePagination, enableColumnFilters,
                    deleteActionsAvailable, addActionsAvailable)
                : BuildHierarchicalTable(req, rows, totalRecords, enablePagination, enableColumnFilters,
                    deleteActionsAvailable, addActionsAvailable);
            ContratoMenuDocumental.AplicarMenuDocumental(tabla, req, BuildDeleteDocumentMenuAction());
            return tabla;
        }

        private static DynamicUiTableDto BuildFlatDocumentsTable(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            List<UiRowDto> rows,
            int totalRecords,
            bool enablePagination,
            bool enableColumnFilters,
            bool deleteActionsAvailable,
            bool addActionsAvailable)
        {
            return new DynamicUiTableDto
            {
                TableId = string.IsNullOrWhiteSpace(req.TableId) ? "InboxListaDocumentosRadicado" : req.TableId,
                Title = "Documentos relacionados",
                Columns =
                [
                    new UiColumnDto
                    {
                        Key = "TIPODOCUMENTO",
                        ColumnName = "TIPODOCUMENTO",
                        HeaderName = "Documento",
                        DataType = "text",
                        RenderType = "grid_text",
                        Visible = true,
                        Sortable = true,
                        Filterable = enableColumnFilters,
                        Order = 1,
                        Width = 320
                    },
                    new UiColumnDto
                    {
                        Key = "acciones",
                        ColumnName = "acciones",
                        HeaderName = string.Empty,
                        DataType = "action",
                        RenderType = "grid_actions",
                        IsActionColumn = true,
                        Visible = true,
                        Sortable = false,
                        Filterable = false,
                        Order = 2,
                        Width = 84
                    }
                ],
                Rows = rows,
                RowActions = [],
                CellActions =
                [
                    new UiCellActionDto
                    {
                        ColumnKey = "acciones",
                        Action = new UiActionDto
                        {
                            ActionId = "documento_menu",
                            Label = "Acciones",
                            Placement = "row",
                            Presentation = "icon_button",
                            Behavior = "client_event",
                            Tone = "primary",
                            BehaviorConfig = new Dictionary<string, object?>
                            {
                                ["menuItems"] = addActionsAvailable || deleteActionsAvailable
                                    ? new[] { "ver_documento", "acciones_avanzadas" }
                                    : new[] { "ver_documento" }
                            }
                        }
                    }
                ],
                MenuActions = BuildMenuActions(deleteActionsAvailable, addActionsAvailable),
                Pagination = enablePagination
                    ? new PaginationDto
                    {
                        Page = req.Page <= 0 ? 1 : req.Page,
                        PageSize = req.PageSize <= 0 ? 25 : req.PageSize,
                        Total = totalRecords
                    }
                    : null,
                Sorting = new SortingDto
                {
                    SortField = string.IsNullOrWhiteSpace(req.SortField) ? "TIPODOCUMENTO" : req.SortField,
                    SortDir = string.IsNullOrWhiteSpace(req.SortDir) ? "ASC" : req.SortDir
                }
            };
        }

        private static DynamicUiTableDto BuildHierarchicalTable(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            List<UiRowDto> rows,
            int totalRecords,
            bool enablePagination,
            bool enableColumnFilters,
            bool deleteActionsAvailable,
            bool addActionsAvailable)
        {
            return new DynamicUiTableDto
            {
                TableId = string.IsNullOrWhiteSpace(req.TableId) ? "InboxListaDocumentosRadicado" : req.TableId,
                Title = "Documentos relacionados",
                Columns =
                [
                    new UiColumnDto { Key = "ID", ColumnName = "ID", HeaderName = "ID", DataType = "number", RenderType = "grid_text", Visible = false, Sortable = true, Filterable = enableColumnFilters, Order = 1 },
                    new UiColumnDto { Key = "TIPODOCUMENTO", ColumnName = "TIPODOCUMENTO", HeaderName = "Documento", DataType = "text", RenderType = "grid_text", Visible = true, Sortable = true, Filterable = enableColumnFilters, Order = 2, Width = 220 },
                    new UiColumnDto { Key = "ESTADO_FIRMA_DIGITAL", ColumnName = "ESTADO_FIRMA_DIGITAL", HeaderName = "Estado firma", DataType = "text", RenderType = "grid_chip", Visible = true, Sortable = true, Filterable = enableColumnFilters, Order = 3, Width = 180 },
                    new UiColumnDto { Key = "PAG", ColumnName = "PAG", HeaderName = "Paginas", DataType = "number", RenderType = "grid_text", Visible = true, Sortable = true, Filterable = enableColumnFilters, Order = 4, Width = 100 }
                ],
                Rows = rows,
                RowActions = BuildHierarchicalRowActions(deleteActionsAvailable, addActionsAvailable),
                Pagination = enablePagination
                    ? new PaginationDto
                    {
                        Page = req.Page <= 0 ? 1 : req.Page,
                        PageSize = req.PageSize <= 0 ? 25 : req.PageSize,
                        Total = totalRecords
                    }
                    : null,
                Sorting = new SortingDto
                {
                    SortField = string.IsNullOrWhiteSpace(req.SortField) ? "ID" : req.SortField,
                    SortDir = string.IsNullOrWhiteSpace(req.SortDir) ? "ASC" : req.SortDir
                }
            };
        }

        private static List<UiActionDto> BuildMenuActions(bool deleteActionsAvailable, bool addActionsAvailable)
        {
            var actions = new List<UiActionDto> { BuildViewDocumentMenuAction() };
            if (deleteActionsAvailable || addActionsAvailable)
                actions.Add(BuildAdvancedActionsMenu(deleteActionsAvailable, addActionsAvailable));
            return actions;
        }

        private static UiActionDto BuildAdvancedActionsMenu(bool deleteActionsAvailable, bool addActionsAvailable)
        {
            var children = new List<UiActionDto>();
            if (addActionsAvailable)
                children.Add(new UiActionDto
                {
                    ActionId = "agregar_item",
                    Label = "Agregar",
                    Placement = "row",
                    Presentation = "menu_item",
                    Behavior = "api_call",
                    Tone = "info"
                });

            if (deleteActionsAvailable)
            {
                children.Add(BuildDeleteDocumentMenuAction());
            }

            return new UiActionDto
            {
                ActionId = "acciones_avanzadas",
                Label = "Acciones avanzadas",
                Placement = "row",
                Presentation = "menu_item",
                Behavior = "menu_group",
                Children = children
            };
        }

        private static List<UiActionDto> BuildHierarchicalRowActions(bool deleteActionsAvailable, bool addActionsAvailable)
        {
            var actions = new List<UiActionDto>
            {
                BuildViewDocumentRowAction()
            };
            if (addActionsAvailable)
                actions.Add(new UiActionDto
                {
                    ActionId = "agregar_item",
                    Label = "Agregar",
                    Placement = "row",
                    Presentation = "menu_item",
                    Behavior = "api_call",
                    Tone = "info"
                });

            if (deleteActionsAvailable)
            {
                actions.Add(BuildDeleteDocumentRowAction());
            }

            return actions;
        }

        private static UiActionDto BuildDeleteDocumentRowAction()
        {
            return BuildDeleteDocumentAction("menu_item");
        }

        private static UiActionDto BuildDeleteDocumentMenuAction()
        {
            return BuildDeleteDocumentAction("menu_item");
        }

        private static UiActionDto BuildDeleteDocumentAction(string presentation)
        {
            return new UiActionDto
            {
                ActionId = "eliminar_item",
                Label = "Eliminar",
                Placement = "row",
                Presentation = presentation,
                Behavior = "client_event",
                Tone = "danger",
                RequiresConfirm = true,
                ConfirmTitle = "Eliminar",
                ConfirmMessage = "¿Desea eliminar el item?",
                Request = BuildDeleteDocumentRequest(),
                BehaviorConfig = BuildDeleteDocumentBehaviorConfig()
            };
        }

        private static DynamicUiActionRequestDto BuildDeleteDocumentRequest()
        {
            return new DynamicUiActionRequestDto
            {
                RowIdField = "ID_ALMACEN",
                PayloadFields = new Dictionary<string, string>
                {
                    ["IdAlmacen"] = "ID_ALMACEN",
                    ["NombreGabinete"] = "NOMBRE_GABINETE",
                    ["SourceModule"] = "SOURCE_MODULE"
                }
            };
        }

        private static Dictionary<string, object?> BuildDeleteDocumentBehaviorConfig()
        {
            return new Dictionary<string, object?>
            {
                ["eventName"] = "gestor_documental.eliminar_documento",
                ["endpoint"] = "/api/gestor-documental/eliminar-documento/{IdAlmacen}",
                ["method"] = "DELETE",
                ["pathParameter"] = "IdAlmacen",
                ["queryParameters"] = new Dictionary<string, string>
                {
                    ["nombreGabinete"] = "NombreGabinete",
                    ["sourceModule"] = "SourceModule"
                }
            };
        }

        private static UiActionDto BuildViewDocumentRowAction()
        {
            return new UiActionDto
            {
                ActionId = "ver_documento",
                Label = "Ver documento",
                Placement = "row",
                Presentation = "button",
                Behavior = "client_event",
                Tone = "primary",
                Request = BuildViewDocumentRequest(),
                BehaviorConfig = BuildViewDocumentBehaviorConfig()
            };
        }

        private static UiActionDto BuildViewDocumentMenuAction()
        {
            return new UiActionDto
            {
                ActionId = "ver_documento",
                Label = "Ver documento",
                Placement = "row",
                Presentation = "menu_item",
                Behavior = "client_event",
                Tone = "primary",
                Request = BuildViewDocumentRequest(),
                BehaviorConfig = BuildViewDocumentBehaviorConfig()
            };
        }

        private static DynamicUiActionRequestDto BuildViewDocumentRequest()
        {
            return new DynamicUiActionRequestDto
            {
                RowIdField = "ID",
                PayloadFields = new Dictionary<string, string>
                {
                    ["IdDocumento"] = "ID",
                    ["NombreGabinete"] = "NOMBRE_GABINETE"
                }
            };
        }

        private static Dictionary<string, object?> BuildViewDocumentBehaviorConfig()
        {
            return new Dictionary<string, object?>
            {
                ["eventName"] = "gestor_documental.ver_documento",
                ["endpoint"] = "/api/gestor-documental/documentos/visualizacion/resolve",
                ["method"] = "POST"
            };
        }

        private static string ResolveDocumentLabel(string? tipoDocumento, long idDocumento)
        {
            var normalized = tipoDocumento?.Trim();
            if (!string.IsNullOrWhiteSpace(normalized))
            {
                return normalized;
            }

            return $"DOC {idDocumento}";
        }

        private static AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?> ResolveViewAction(ListaDocumentosRadicadosTreeActionRequestDto req)
        {
            if (req.Payload == null)
            {
                return ValidationAction("Payload", "Payload requerido para ver_documento");
            }

            var documentId = TryGetLong(req.Payload, "IdDocumento");
            if (documentId <= 0)
            {
                documentId = TryGetLong(req.Payload, "DocumentId");
            }
            var nombreGabinete = TryGetString(req.Payload, "NombreGabinete");
            if (documentId <= 0 || string.IsNullOrWhiteSpace(nombreGabinete))
            {
                return ValidationAction("Payload", "IdDocumento/DocumentId y NombreGabinete son requeridos para ver_documento");
            }

            return new AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>
            {
                success = true,
                message = "OK",
                data = new ListaDocumentosRadicadosTreeMutationResultDto
                {
                    Operation = "view",
                    AffectedRowId = req.RowId,
                    ParentRowId = req.ParentRowId,
                    RequiresReloadNode = false,
                    Row = null,
                    DocumentResolveRequest = new ListaDocumentosRadicadosResolveRequestDto
                    {
                        NombreGabinete = nombreGabinete,
                        IdDocumento = documentId
                    }
                },
                meta = new AppMeta { Status = "success" },
                errors = []
            };
        }

        private static AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?> SuccessAction(
            string operation,
            ListaDocumentosRadicadosTreeActionRequestDto req,
            bool requiresReloadNode)
        {
            return new AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>
            {
                success = true,
                message = "OK",
                data = new ListaDocumentosRadicadosTreeMutationResultDto
                {
                    Operation = operation,
                    AffectedRowId = req.RowId,
                    ParentRowId = req.ParentRowId,
                    RequiresReloadNode = requiresReloadNode,
                    Row = null,
                    DocumentResolveRequest = null
                },
                meta = new AppMeta { Status = "success" },
                errors = []
            };
        }

        private static string TryGetString(Dictionary<string, object?> payload, string key)
        {
            if (!payload.TryGetValue(key, out var value) || value == null)
            {
                return string.Empty;
            }

            return value.ToString()?.Trim() ?? string.Empty;
        }

        private static long TryGetLong(Dictionary<string, object?> payload, string key)
        {
            if (!payload.TryGetValue(key, out var value) || value == null)
            {
                return 0;
            }

            return long.TryParse(value.ToString(), out var parsed) ? parsed : 0;
        }

        private static AppResponses<object> Validation(string field, string message)
        {
            return new AppResponses<object>
            {
                success = false,
                message = message,
                data = null!,
                meta = ErrorMeta("validation"),
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Code = "GD_LISTA_DOCUMENTOS_VALIDATION",
                        Field = field,
                        Message = message,
                        UserMessage = message
                    }
                ]
            };
        }

        private static AppResponses<object> Error(string code, string message)
        {
            return new AppResponses<object>
            {
                success = false,
                message = message,
                data = null!,
                meta = ErrorMeta("error"),
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Code = code,
                        Field = "query",
                        Message = message,
                        UserMessage = "No fue posible consultar la lista de documentos"
                    }
                ]
            };
        }

        private static AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?> ValidationAction(string field, string message)
        {
            return new AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>
            {
                success = false,
                message = message,
                data = null,
                meta = ErrorMeta("validation"),
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Code = "GD_LISTA_DOCUMENTOS_ACTION_VALIDATION",
                        Field = field,
                        Message = message,
                        UserMessage = message
                    }
                ]
            };
        }

        private static AppMeta ErrorMeta(string status)
        {
            return new AppMeta
            {
                Status = status,
                RequestId = Guid.NewGuid().ToString("N")
            };
        }
    }
}


