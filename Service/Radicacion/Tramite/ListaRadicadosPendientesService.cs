using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Usuario;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IListaRadicadosPendientesService
    {
        /// <summary>
        /// Obtiene la lista de radicados pendientes de un usuario de gestion.
        /// </summary>
        Task<AppResponses<List<ListaRadicadosPendientesDto>>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias);
    }

    public sealed class ListaRadicadosPendientesService : IListaRadicadosPendientesService
    {
        private readonly IRemitDestInternoR _remitDestInternoRepository;
        private readonly ISystemPlantillaRadicadoR _plantillaRepository;
        private readonly IListaRadicadosPendientesRepository _radicadosPendientesRepository;
        private readonly IMapper _mapper;

        public ListaRadicadosPendientesService(
            IRemitDestInternoR remitDestInternoRepository,
            ISystemPlantillaRadicadoR plantillaRepository,
            IListaRadicadosPendientesRepository radicadosPendientesRepository,
            IMapper mapper)
        {
            _remitDestInternoRepository = remitDestInternoRepository;
            _plantillaRepository = plantillaRepository;
            _radicadosPendientesRepository = radicadosPendientesRepository;
            _mapper = mapper;
        }

        public async Task<AppResponses<List<ListaRadicadosPendientesDto>>> SolicitaListaRadicadosPendientes(
            int idUsuarioGestion,
            string defaultDbAlias)
        {
            if (idUsuarioGestion <= 0)
            {
                return new AppResponses<List<ListaRadicadosPendientesDto>>
                {
                    success = false,
                    message = "IdUsuarioGestion requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "idUsuarioGestion",
                            Message = "IdUsuarioGestion requerido",
                            Type = "Validation"
                        }
                    ],
                    data = []
                };
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return new AppResponses<List<ListaRadicadosPendientesDto>>
                {
                    success = false,
                    message = "DefaultDbAlias requerido",
                    errors =
                    [
                        new AppError
                        {
                            Field = "defaultDbAlias",
                            Message = "DefaultDbAlias requerido",
                            Type = "Validation"
                        }
                    ],
                    data = []
                };
            }

            try
            {
                var usuarioGestion = await _remitDestInternoRepository
                    .SolicitaEstructuraIdUsuarioGestion(idUsuarioGestion, defaultDbAlias);

                if (!usuarioGestion.success || usuarioGestion.data == null)
                {
                    return new AppResponses<List<ListaRadicadosPendientesDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null!
                    };
                }

                var idUsuarioRadicacion = usuarioGestion.data.Relacion_Id_Usuario_Radicacion;

                if (idUsuarioRadicacion <= 0)
                {
                    return new AppResponses<List<ListaRadicadosPendientesDto>>
                    {
                        success = false,
                        message = "El usuario radicador relacionado al usuario de gestión es null o 0",
                        errors =
                        [
                            new AppError
                            {
                                Field = "usuarioGestion.data.Relacion_Id_Usuario_Radicacion",
                                Message = "El usuario radicador relacionado al usuario de gestión es null o 0",
                                Type = "Validation"
                            }
                        ],
                        data = []
                    };
                }

                var plantilla = await _plantillaRepository
                    .SolicitaEstructuraPlantillaRadicacionDefault(defaultDbAlias);

                if (!plantilla.success || plantilla.data == null)
                {
                    return new AppResponses<List<ListaRadicadosPendientesDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null!
                    };
                }

                var lista = await _radicadosPendientesRepository.SolicitaListaRadicadosPendientes(
                    plantilla.data.id_Plantilla,
                    idUsuarioRadicacion,
                    defaultDbAlias);

                if (!lista.success)
                {
                    return new AppResponses<List<ListaRadicadosPendientesDto>>
                    {
                        success = false,
                        message = lista.message,
                        errors = lista.errors,
                        data = []
                    };
                }

                if (lista.data == null || lista.data.Count == 0)
                {
                    return new AppResponses<List<ListaRadicadosPendientesDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null!
                    };
                }

                var dto = _mapper.Map<List<ListaRadicadosPendientesDto>>(lista.data);
                return new AppResponses<List<ListaRadicadosPendientesDto>>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = dto
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ListaRadicadosPendientesDto>>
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
                    data = []
                };
            }
        }
    }
}


