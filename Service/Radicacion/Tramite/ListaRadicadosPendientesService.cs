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

                var plantilla = await _plantillaRepository
                    .SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);

                if (!plantilla.success || plantilla.data == null)
                {
                    return SuccessNoResults();
                }

                var lista = await _radicadosPendientesRepository.SolicitaListaRadicadosPendientes(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion,
                    defaultDbAlias);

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

                if (lista.data == null || lista.data.Count == 0)
                {
                    return SuccessNoResults();
                }

                var dto = _mapper.Map<List<ListaRadicadosPendientesDto>>(lista.data);
                var table = await _dynamicUiTableBuilder.BuildAsync(new DynamicUiTableBuildInput
                {
                    Request = new DynamicUiTableQueryRequestDto
                    {
                        TableId = "lista-radicados-pendientes",
                        DefaultDbAlias = defaultDbAlias,
                        Page = 1,
                        PageSize = dto.Count,
                        SortField = "consecutivo_radicado",
                        SortDir = "desc",
                        IncludeConfig = true,
                        UseColumnConfigFromDb = false
                    },
                    Rows = dto.Cast<object>().ToList(),
                    Total = dto.Count,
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
                Key = "consecutivo_radicado",
                ColumnName = "consecutivo_radicado",
                HeaderName = "Numero Radicado",
                DataType = "text",
                RenderType = "grid_text",
                Visible = true,
                Sortable = true,
                Order = 2,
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
                Order = 3,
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
                Order = 4,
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
                            ["id_estado_radicado"] = "id_estado_radicado"
                        }
                    }
                }
            }
        ];
    }
}
