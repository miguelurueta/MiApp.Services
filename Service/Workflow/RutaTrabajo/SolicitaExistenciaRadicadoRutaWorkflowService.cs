using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;

namespace MiApp.Services.Service.Workflow.RutaTrabajo
{
    /// <summary>
    /// Servicio para verificar existencia de radicado en ruta workflow.
    /// </summary>
    public interface ISolicitaExistenciaRadicadoRutaWorkflowService
    {
        /// <summary>
        /// Ejecuta la verificacion de existencia de radicado por ruta workflow.
        /// </summary>
        /// <param name="consecutivoRadicado">Consecutivo de radicado.</param>
        /// <param name="nombreRuta">Nombre/sufijo de ruta workflow.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <returns>AppResponses con el DTO de existencia.</returns>
        Task<AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>> SolicitaExistenciaRadicadoRutaWorkflowAsync(
            string consecutivoRadicado,
            string nombreRuta,
            string defaultDbAlias);
    }

    public sealed class SolicitaExistenciaRadicadoRutaWorkflowService : ISolicitaExistenciaRadicadoRutaWorkflowService
    {
        private readonly ISolicitaExistenciaRadicadoRutaWorkflowRepository _repository;
        private readonly IMapper _mapper;

        public SolicitaExistenciaRadicadoRutaWorkflowService(
            ISolicitaExistenciaRadicadoRutaWorkflowRepository repository,
            IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        /// <inheritdoc />
        public async Task<AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>> SolicitaExistenciaRadicadoRutaWorkflowAsync(
            string consecutivoRadicado,
            string nombreRuta,
            string defaultDbAlias)
        {
            try
            {
                var result = await _repository.SolicitaExistenciaRadicadoRutaWorkflowAsync(
                    consecutivoRadicado,
                    nombreRuta,
                    defaultDbAlias);

                if (!result.success)
                {
                    return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                    {
                        success = false,
                        message = result.message,
                        data = new SolicitaExistenciaRadicadoRutaWorkflowDto
                        {
                            Radicado = consecutivoRadicado?.Trim() ?? string.Empty,
                            IdTareaWorkflow = 0,
                            EstadoExistenciaRadicado = "NO"
                        },
                        errors = result.errors
                    };
                }

                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = true,
                    message = result.message,
                    data = _mapper.Map<SolicitaExistenciaRadicadoRutaWorkflowDto>(result.data),
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<SolicitaExistenciaRadicadoRutaWorkflowDto>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaExistenciaRadicadoRutaWorkflow",
                    data = new SolicitaExistenciaRadicadoRutaWorkflowDto
                    {
                        Radicado = consecutivoRadicado?.Trim() ?? string.Empty,
                        IdTareaWorkflow = 0,
                        EstadoExistenciaRadicado = "NO"
                    },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "consecutivoRadicado",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }
    }
}
