using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using MiApp.Services.Service.UI.MuiTable;
using MiApp.Services.Service.Usuario;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IListaRadicadosPendientesService
    {
        /// <summary>
        /// Obtiene la lista de radicados pendientes de un usuario de gestion en formato de tabla dinamica.
        /// </summary>
        Task<AppResponses<DynamicUiTableDto>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias);

        /// <summary>
        /// Obtiene la lista de radicados pendientes con request AppTable server-side.
        /// </summary>
        Task<AppResponses<DynamicUiTableDto>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias,
            DynamicUiTableQueryRequestDto request);
    }

    public sealed class ListaRadicadosPendientesService : IListaRadicadosPendientesService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly IListaRadicadosPendientesRepository _radicadosPendientesRepository;
        private readonly IDynamicUiTableBuilder _dynamicUiTableBuilder;
        private readonly IMapper _mapper;

        public ListaRadicadosPendientesService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            IListaRadicadosPendientesRepository radicadosPendientesRepository,
            IDynamicUiTableBuilder dynamicUiTableBuilder,
            IMapper mapper)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _radicadosPendientesRepository = radicadosPendientesRepository;
            _dynamicUiTableBuilder = dynamicUiTableBuilder;
            _mapper = mapper;
        }

        public async Task<AppResponses<DynamicUiTableDto>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            return await SolicitaListaRadicadosPendientes(
                idUsuarioGestion,
                defaultDbAlias,
                new DynamicUiTableQueryRequestDto
                {
                    TableId = "lista-radicados-pendientes",
                    Page = 1,
                    PageSize = 0,
                    SortField = "id_estado_radicado",
                    SortDir = "desc",
                    IncludeConfig = true,
                    UseColumnConfigFromDb = false
                });
        }

        /// <summary>Lista pendientes propios de la plantilla entrante validada conservando paginación, búsqueda, orden y vacío legítimo.</summary>
        /// <param name="idUsuarioGestion">Actor de Gestión autenticado que determina el usuario radicador.</param>
        /// <param name="defaultDbAlias">Alias DA procedente de los claims; reemplaza cualquier alias aportado en el body.</param>
        /// <param name="request">Paginación, búsqueda y orden del contrato existente de tabla dinámica.</param>
        /// <returns>Tabla del ámbito autorizado, ausencia legítima o fallo explícito del selector/dependencias.</returns>
        public async Task<AppResponses<DynamicUiTableDto>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias,
            DynamicUiTableQueryRequestDto request)
        {
            if (idUsuarioGestion <= 0)
            {
                return Validation("idUsuarioGestion", "IdUsuarioGestion requerido");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation("defaultDbAlias", "DefaultDbAlias requerido");
            }

            try
            {
                var effectiveRequest = NormalizeRequest(request, defaultDbAlias);
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return SuccessNoResults();
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;
                if (idUsuarioRadicacion <= 0)
                {
                    return Validation(
                        "usuarioGestion.data.Relacion_Id_Usuario_Radicacion",
                        "El usuario radicador relacionado al usuario de gestión es null o 0");
                }
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantilla = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _plantillaRepository, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);

                if (!plantilla.success || plantilla.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<DynamicUiTableDto>(
                        plantilla, null, "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
                        "No fue posible validar la plantilla de radicación.");
                }

                var lista = await _radicadosPendientesRepository.SolicitaListaRadicadosPendientes(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion,
                    defaultDbAlias,
                    effectiveRequest.PageSize > 0 ? effectiveRequest.PageSize : null,
                    effectiveRequest.PageSize > 0 ? (effectiveRequest.Page - 1) * effectiveRequest.PageSize : null,
                    effectiveRequest.Search,
                    effectiveRequest.SortField,
                    effectiveRequest.SortDir);

                if (!lista.success)
                {
                    return new AppResponses<DynamicUiTableDto>
                    {
                        success = false,
                        message = lista.message,
                        errors = lista.errors,
                        data = null!
                    };
                }

                List<ListaRadicadosPendientesDto> dto = lista.data == null || lista.data.Count == 0
                    ? []
                    : _mapper.Map<List<ListaRadicadosPendientesDto>>(lista.data);
                var total = dto.Count;
                if (effectiveRequest.PageSize > 0)
                {
                    var count = await _radicadosPendientesRepository.CuentaListaRadicadosPendientes(
                        plantilla.data.id_Plantilla,
                        idUsuarioRadicacion,
                        defaultDbAlias,
                        effectiveRequest.Search);

                    if (!count.success)
                    {
                        return new AppResponses<DynamicUiTableDto>
                        {
                            success = false,
                            message = count.message,
                            errors = count.errors,
                            data = null!
                        };
                    }

                    total = count.data;
                }
                else if (dto.Count == 0)
                {
                    return SuccessNoResults();
                }

                if (effectiveRequest.PageSize <= 0)
                {
                    effectiveRequest.PageSize = Math.Max(dto.Count, 1);
                }

                var table = await _dynamicUiTableBuilder.BuildAsync(new DynamicUiTableBuildInput
                {
                    Request = effectiveRequest,
                    Rows = dto.Cast<object>().ToList(),
                    Total = total,
                    Actions = [],
                    CellActions = BuildCellActions(),
                    Columns = BuildColumns(),
                    MenuActions = []
                });

                return new AppResponses<DynamicUiTableDto>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = table
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<DynamicUiTableDto>
                {
                    success = false,
                    message = "Error al obtener radicados pendientes",
                    errors =
                    [
                        new AppError
                        {
                            Field = "idUsuarioGestion",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = null!
                };
            }
        }

        private static AppResponses<DynamicUiTableDto> SuccessNoResults() => new()
        {
            success = true,
            message = "Sin resultados",
            errors = [],
            data = null!
        };

        private static AppResponses<DynamicUiTableDto> Validation(string field, string message) => new()
        {
            success = false,
            message = message,
            errors =
            [
                new AppError
                {
                    Field = field,
                    Message = message,
                    Type = "Validation"
                }
            ],
            data = null!
        };

        private static DynamicUiTableQueryRequestDto NormalizeRequest(
            DynamicUiTableQueryRequestDto? request,
            string defaultDbAlias)
        {
            var effective = request ?? new DynamicUiTableQueryRequestDto();
            effective.TableId = string.IsNullOrWhiteSpace(effective.TableId)
                ? "lista-radicados-pendientes"
                : effective.TableId;
            effective.DefaultDbAlias = defaultDbAlias;
            effective.Page = effective.Page <= 0 ? 1 : effective.Page;
            effective.PageSize = effective.PageSize < 0 ? 25 : Math.Min(effective.PageSize, 100);
            effective.Search = effective.Search?.Trim() ?? string.Empty;
            effective.SortField = NormalizeSortField(effective.SortField);
            effective.SortDir = string.Equals(effective.SortDir, "asc", StringComparison.OrdinalIgnoreCase)
                ? "asc"
                : "desc";
            effective.IncludeConfig = true;
            effective.UseColumnConfigFromDb = false;
            return effective;
        }

        private static string NormalizeSortField(string sortField)
        {
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "id_estado_radicado",
                "consecutivo_radicado",
                "remitente",
                "tramite",
                "fecha_registro"
            };

            return allowed.Contains(sortField) ? sortField : "id_estado_radicado";
        }

        private static List<UiColumnDto> BuildColumns() =>
        [
            new UiColumnDto
            {
                Key = "id_estado_radicado",
                ColumnName = "id_estado_radicado",
                HeaderName = "IdEstadoRadicado",
                DataType = "number",
                RenderType = "hidden",
                Visible = false,
                Sortable = false,
                Order = 1,
                Width = 0
            },
            new UiColumnDto
            {
                Key = "id_tarea_workflow",
                ColumnName = "id_tarea_workflow",
                HeaderName = "IdTareaWorkflow",
                DataType = "number",
                RenderType = "hidden",
                Visible = false,
                Sortable = false,
                Order = 2,
                Width = 0
            },
            new UiColumnDto
            {
                Key = "consecutivo_radicado",
                ColumnName = "consecutivo_radicado",
                HeaderName = "Numero Radicado",
                DataType = "text",
                RenderType = "grid_text",
                Visible = true,
                Sortable = true,
                Order = 3,
                Width = 180
            },
            new UiColumnDto
            {
                Key = "remitente",
                ColumnName = "remitente",
                HeaderName = "Remitente",
                DataType = "text",
                RenderType = "grid_text",
                Visible = true,
                Sortable = true,
                Order = 4,
                Width = 220
            },
            new UiColumnDto
            {
                Key = "tramite",
                ColumnName = "tramite",
                HeaderName = "Tramite",
                DataType = "text",
                RenderType = "grid_text",
                Visible = true,
                Sortable = true,
                Order = 5,
                Width = 220
            },
            new UiColumnDto
            {
                Key = "fecha_registro",
                ColumnName = "fecha_registro",
                HeaderName = "Fecha",
                DataType = "date",
                RenderType = "grid_date",
                Visible = true,
                Sortable = true,
                Order = 6,
                Width = 140
            }
        ];

        private static List<UiCellActionDto> BuildCellActions() =>
        [
            new UiCellActionDto
            {
                ColumnKey = "actions",
                Action = new UiActionDto
                {
                    ActionId = "asignacion-tarea",
                    Label = "asignacion de tarea",
                    Placement = "row",
                    Presentation = "button",
                    Behavior = "client_event",
                    Tone = "primary",
                    Request = new DynamicUiActionRequestDto
                    {
                        RowIdField = "id_estado_radicado",
                        PayloadFields = new Dictionary<string, string>
                        {
                            ["id_estado_radicado"] = "id_estado_radicado",
                            ["id_tarea_workflow"] = "id_tarea_workflow",
                            ["consecutivo_radicado"] = "consecutivo_radicado"
                        }
                    }
                }
            }
        ];
    }
}
