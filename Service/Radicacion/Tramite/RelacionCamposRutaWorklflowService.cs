using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    /// <summary>
    /// Servicio de consulta de campos relacionados entre plantilla y ruta.
    /// </summary>
    public interface IRelacionCamposRutaWorklflowService
    {
        /// <summary>
        /// Consulta los campos relacionados para una plantilla y una ruta.
        /// </summary>
        /// <param name="idPlantillaRadicado">Id de plantilla de radicacion.</param>
        /// <param name="idRuta">Id de ruta.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <returns>AppResponses con listado de campos relacionados.</returns>
        Task<AppResponses<List<RelacionCamposRutaWorklflowDto>>> SolicitaCamposRelacionRutaPlantillaAsync(
            int idPlantillaRadicado,
            int idRuta,
            string defaultDbAlias);
    }

    public sealed class RelacionCamposRutaWorklflowService : IRelacionCamposRutaWorklflowService
    {
        private readonly IRelacionCamposRutaWorklflowRepository _repository;
        private readonly IMapper _mapper;

        public RelacionCamposRutaWorklflowService(
            IRelacionCamposRutaWorklflowRepository repository,
            IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        /// <inheritdoc />
        public async Task<AppResponses<List<RelacionCamposRutaWorklflowDto>>> SolicitaCamposRelacionRutaPlantillaAsync(
            int idPlantillaRadicado,
            int idRuta,
            string defaultDbAlias)
        {
            try
            {
                var result = await _repository.SolicitaCamposRelacionRutaPlantillaAsync(
                    idPlantillaRadicado,
                    idRuta,
                    defaultDbAlias);

                if (!result.success)
                {
                    return new AppResponses<List<RelacionCamposRutaWorklflowDto>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        errors = result.errors
                    };
                }

                var data = result.data ?? [];
                if (data.Count == 0)
                {
                    return new AppResponses<List<RelacionCamposRutaWorklflowDto>>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = [],
                        errors = []
                    };
                }

                return new AppResponses<List<RelacionCamposRutaWorklflowDto>>
                {
                    success = true,
                    message = "OK",
                    data = _mapper.Map<List<RelacionCamposRutaWorklflowDto>>(data),
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<RelacionCamposRutaWorklflowDto>>
                {
                    success = false,
                    message = "Error al obtener campos relacionados plantilla-ruta",
                    data = [],
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idPlantillaRadicado",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }
    }
}
