using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Configuracion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Configuracion;

namespace MiApp.Services.Service.Radicacion.Configuracion
{
    /// <summary>
    /// Servicio de consulta de configuración de plantilla de radicación.
    /// </summary>
    public interface IConfiguracionPlantillaService
    {
        /// <summary>
        /// Obtiene configuración de plantilla por id de plantilla y tipo de radicación.
        /// </summary>
        /// <param name="idPlantilla">Id de plantilla.</param>
        /// <param name="tipoRadicacionPlantilla">Tipo de radicación de la plantilla.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <returns>AppResponses con DTO de configuración; si no hay registros retorna "Sin resultados" con data=null.</returns>
        Task<AppResponses<RaRadConfigPlantillaRadicacionDto?>> SolicitaConfiguracionPlantillaAsync(
            int idPlantilla,
            int tipoRadicacionPlantilla,
            string defaultDbAlias);
    }

    public sealed class ConfiguracionPlantillaService : IConfiguracionPlantillaService
    {
        private readonly IConfiguracionPlantillaRepository _repository;
        private readonly IMapper _mapper;

        public ConfiguracionPlantillaService(
            IConfiguracionPlantillaRepository repository,
            IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        /// <inheritdoc />
        public async Task<AppResponses<RaRadConfigPlantillaRadicacionDto?>> SolicitaConfiguracionPlantillaAsync(
            int idPlantilla,
            int tipoRadicacionPlantilla,
            string defaultDbAlias)
        {
            try
            {
                var result = await _repository.SolicitaConfiguracionPlantillaAsync(
                    idPlantilla,
                    tipoRadicacionPlantilla,
                    defaultDbAlias);

                if (!result.success)
                {
                    return new AppResponses<RaRadConfigPlantillaRadicacionDto?>
                    {
                        success = false,
                        message = result.message,
                        data = null,
                        errors = result.errors
                    };
                }

                if (result.data == null)
                {
                    return new AppResponses<RaRadConfigPlantillaRadicacionDto?>
                    {
                        success = true,
                        message = "Sin resultados",
                        data = null,
                        errors = []
                    };
                }

                return new AppResponses<RaRadConfigPlantillaRadicacionDto?>
                {
                    success = true,
                    message = "OK",
                    data = _mapper.Map<RaRadConfigPlantillaRadicacionDto>(result.data),
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<RaRadConfigPlantillaRadicacionDto?>
                {
                    success = false,
                    message = "Error al obtener configuración de plantilla",
                    data = null,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "idPlantilla",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }
    }
}
