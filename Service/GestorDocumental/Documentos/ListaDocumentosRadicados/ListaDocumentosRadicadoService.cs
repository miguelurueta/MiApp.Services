using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados
{
    public interface IListaDocumentosRadicadoService
    {
        Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias);

        Task<AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>> EjecutaAccionListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeActionRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    public sealed class ListaDocumentosRadicadoService : IListaDocumentosRadicadoService
    {
        private static readonly Regex NombreGabineteRegex = new("^[A-Za-z0-9_]+$", RegexOptions.Compiled);
        private static readonly HashSet<string> CampoRadicadoWhitelist = new(StringComparer.OrdinalIgnoreCase)
        {
            "RADICADO",
            "ENLASE"
        };
        private static readonly HashSet<string> DocumentRelationScopeWhitelist = new(StringComparer.OrdinalIgnoreCase)
        {
            "documentsOnly",
            "includeResponseAttachments",
            "responseAttachmentsOnly"
        };

        private readonly IListaDocumentosRadicadosRepository _repository;
        private readonly ILogger<ListaDocumentosRadicadoService> _logger;

        public ListaDocumentosRadicadoService(
            IListaDocumentosRadicadosRepository repository,
            ILogger<ListaDocumentosRadicadoService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<object>> SolicitaListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            try
            {
                var validationError = ValidateAndNormalizeQueryRequest(req, idUsuarioGestion, defaultDbAlias);
                if (validationError != null)
                {
                    _logger.LogWarning(
                        "ListaDocumentosRadicados query bloqueada por validacion. usuarioid={UsuarioId}, alias={Alias}, viewMode={ViewMode}, nombreGabinete={NombreGabinete}, campoRadicado={CampoRadicado}, radicado={Radicado}",
                        idUsuarioGestion,
                        defaultDbAlias,
                        req?.ViewMode,
                        req?.NombreGabinete,
                        req?.CampoRadicado,
                        req?.Radicado);
                    return validationError;
                }

                _logger.LogInformation(
                    "ListaDocumentosRadicados query iniciada. usuarioid={UsuarioId}, alias={Alias}, viewMode={ViewMode}, nombreGabinete={NombreGabinete}, campoRadicado={CampoRadicado}, radicado={Radicado}, documentRelationScope={DocumentRelationScope}, enablePagination={EnablePagination}, page={Page}, pageSize={PageSize}",
                    idUsuarioGestion,
                    defaultDbAlias,
                    req.ViewMode,
                    req.NombreGabinete,
                    req.CampoRadicado,
                    req.Radicado,
                    req.DocumentRelationScope,
                    req.EnablePagination ?? true,
                    req.Page,
                    req.PageSize);

                var repoResult = await _repository.SolicitaDocumentosRelacionadosAsync(req, defaultDbAlias);
                if (!repoResult.success)
                {
                    return new AppResponses<object>
                    {
                        success = false,
                        message = repoResult.message,
                        data = null!,
                        meta = repoResult.meta,
                        errors = repoResult.errors
                    };
                }

                var totalRecords = repoResult.data?.TotalRecords ?? 0;
                var rows = MapRows(repoResult.data?.Rows, req.ViewMode, req.NombreGabinete);

                if (string.Equals(req.ViewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(req.ParentRowId))
                {
                    rows = [];
                }

                totalRecords = Math.Max(totalRecords, rows.Count);
                object payload;
                if (req.IncludeConfig)
                {
                    payload = BuildTable(req, rows, totalRecords);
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
                    "ListaDocumentosRadicados query finalizada. usuarioid={UsuarioId}, alias={Alias}, viewMode={ViewMode}, nombreGabinete={NombreGabinete}, campoRadicado={CampoRadicado}, radicado={Radicado}, documentRelationScope={DocumentRelationScope}, enablePagination={EnablePagination}, rowCount={RowCount}, totalRecords={TotalRecords}",
                    idUsuarioGestion,
                    defaultDbAlias,
                    req.ViewMode,
                    req.NombreGabinete,
                    req.CampoRadicado,
                    req.Radicado,
                    req.DocumentRelationScope,
                    req.EnablePagination ?? true,
                    rows.Count,
                    totalRecords);

                return new AppResponses<object>
                {
                    success = true,
                    message = rows.Count == 0 ? "Sin resultados" : "OK",
                    data = payload,
                    meta = new AppMeta
                    {
                        Status = "success",
                        Total = totalRecords,
                        Page = req.Page <= 0 ? 1 : req.Page,
                        PageSize = req.PageSize <= 0 ? 25 : req.PageSize
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en SolicitaListaDocumentosRadicadosTreeAsync");
                return Error("Error consultando lista de documentos radicados", ex.Message);
            }
        }

        public Task<AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>> EjecutaAccionListaDocumentosRadicadosTreeAsync(
            ListaDocumentosRadicadosTreeActionRequestDto req,
            int idUsuarioGestion,
            string defaultDbAlias)
        {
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
                _logger.LogInformation(
                    "ListaDocumentosRadicados action ejecutada. usuarioid={UsuarioId}, alias={Alias}, actionId={ActionId}, rowId={RowId}",
                    idUsuarioGestion,
                    defaultDbAlias,
                    actionId,
                    req.RowId);

                return actionId switch
                {
                    "ver_documento" => Task.FromResult(ResolveViewAction(req)),
                    "agregar_item" => Task.FromResult(SuccessAction("added", req, true)),
                    "eliminar_item" => Task.FromResult(SuccessAction("deleted", req, true)),
                    _ => Task.FromResult(ValidationAction("ActionId", $"ActionId no soportado: {req.ActionId}"))
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error en EjecutaAccionListaDocumentosRadicadosTreeAsync");
                return Task.FromResult(new AppResponses<ListaDocumentosRadicadosTreeMutationResultDto?>
                {
                    success = false,
                    message = "Error ejecutando accion",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "action",
                            Message = ex.Message
                        }
                    ]
                });
            }
        }

        private static bool IsSupportedViewMode(string? viewMode)
        {
            return string.Equals(viewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)
                || string.Equals(viewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase);
        }

        private static AppResponses<object>? ValidateAndNormalizeQueryRequest(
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

            req.ViewMode = req.ViewMode?.Trim() ?? string.Empty;
            req.NombreGabinete = req.NombreGabinete?.Trim() ?? string.Empty;
            req.CampoRadicado = req.CampoRadicado?.Trim() ?? string.Empty;
            req.Radicado = req.Radicado?.Trim() ?? string.Empty;
            req.TableId = req.TableId?.Trim() ?? string.Empty;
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

            if (string.IsNullOrWhiteSpace(req.NombreGabinete))
            {
                return Validation("NombreGabinete", "NombreGabinete requerido");
            }

            if (!NombreGabineteRegex.IsMatch(req.NombreGabinete))
            {
                return Validation("NombreGabinete", "NombreGabinete invalido");
            }

            if (string.IsNullOrWhiteSpace(req.CampoRadicado))
            {
                return Validation("CampoRadicado", "CampoRadicado requerido");
            }

            if (!CampoRadicadoWhitelist.Contains(req.CampoRadicado))
            {
                return Validation("CampoRadicado", "CampoRadicado invalido");
            }

            if (string.IsNullOrWhiteSpace(req.Radicado))
            {
                return Validation("Radicado", "Radicado requerido");
            }

            if (!DocumentRelationScopeWhitelist.Contains(req.DocumentRelationScope))
            {
                return Validation("DocumentRelationScope", "DocumentRelationScope invalido");
            }

            req.CampoRadicado = req.CampoRadicado.ToUpperInvariant();
            return null;
        }

        private static List<UiRowDto> MapRows(
            IEnumerable<ListaDocumentosRadicadosLegacyRowDto>? data,
            string viewMode,
            string? nombreGabinete)
        {
            var rows = new List<UiRowDto>();
            var gabinete = nombreGabinete?.Trim() ?? string.Empty;
            foreach (var row in data ?? [])
            {
                var rowId = $"doc-{row.ID}";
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
                        ["NOMBRE_GABINETE"] = gabinete
                    },
                    Meta = new Dictionary<string, object?>
                    {
                        ["NodeType"] = "documento",
                        ["ParentId"] = string.Equals(viewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase) ? null : "root",
                        ["HasChildren"] = false,
                        ["CanAddChild"] = false,
                        ["CanDelete"] = true,
                        ["DocumentId"] = row.ID,
                        ["NombreGabinete"] = gabinete
                    }
                });
            }

            return rows;
        }

        private static DynamicUiTableDto BuildTable(ListaDocumentosRadicadosTreeQueryRequestDto req, List<UiRowDto> rows, int totalRecords)
        {
            var enablePagination = req.EnablePagination ?? true;
            var enableColumnFilters = req.EnableColumnFilters ?? true;
            if (string.Equals(req.ViewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase))
            {
                return BuildFlatDocumentsTable(req, rows, totalRecords, enablePagination, enableColumnFilters);
            }

            return BuildHierarchicalTable(req, rows, totalRecords, enablePagination, enableColumnFilters);
        }

        private static DynamicUiTableDto BuildFlatDocumentsTable(
            ListaDocumentosRadicadosTreeQueryRequestDto req,
            List<UiRowDto> rows,
            int totalRecords,
            bool enablePagination,
            bool enableColumnFilters)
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
                                ["menuItems"] = new[] { "ver_documento", "acciones_avanzadas" }
                            }
                        }
                    }
                ],
                MenuActions =
                [
                    BuildViewDocumentMenuAction(),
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
                                ActionId = "agregar_item",
                                Label = "Agregar",
                                Placement = "row",
                                Presentation = "menu_item",
                                Behavior = "api_call",
                                Tone = "info"
                            },
                            new UiActionDto
                            {
                                ActionId = "eliminar_item",
                                Label = "Eliminar",
                                Placement = "row",
                                Presentation = "menu_item",
                                Behavior = "api_call",
                                Tone = "danger",
                                RequiresConfirm = true,
                                ConfirmTitle = "Eliminar",
                                ConfirmMessage = "¿Desea eliminar el item?"
                            }
                        ]
                    }
                ],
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
            bool enableColumnFilters)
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
                RowActions =
                [
                    BuildViewDocumentRowAction(),
                    new UiActionDto { ActionId = "agregar_item", Label = "Agregar", Placement = "row", Presentation = "menu_item", Behavior = "api_call", Tone = "info" },
                    new UiActionDto { ActionId = "eliminar_item", Label = "Eliminar", Placement = "row", Presentation = "menu_item", Behavior = "api_call", Tone = "danger", RequiresConfirm = true, ConfirmTitle = "Eliminar", ConfirmMessage = "¿Desea eliminar el item?" }
                ],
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
                meta = new AppMeta { Status = "validation" },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }

        private static AppResponses<object> Error(string message, string details)
        {
            return new AppResponses<object>
            {
                success = false,
                message = message,
                data = null!,
                meta = new AppMeta { Status = "error" },
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Field = "query",
                        Message = details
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
                meta = new AppMeta { Status = "validation" },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}


