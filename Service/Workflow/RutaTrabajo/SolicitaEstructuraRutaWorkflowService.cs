using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.DTOs.DTOs.Workflow.RutaTrabajo;
using MiApp.Models.Models.Workflow.RutaTrabajo;
using MiApp.Repository.Repositorio.Workflow.RutaTrabajo;

namespace MiApp.Services.Service.Workflow.RutaTrabajo
{
    /// <summary>
    /// Servicio para consultar la estructura activa de rutas workflow.
    /// </summary>
    public interface ISolicitaEstructuraRutaWorkflowService
    {
        /// <summary>
        /// Obtiene la lista de rutas workflow activas.
        /// </summary>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <returns>AppResponses con la lista de rutas activas mapeadas a DTO.</returns>
        Task<AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>> SolicitaEstructuraRutaWorkflowAsync(string defaultDbAlias);
    }

    public sealed class SolicitaEstructuraRutaWorkflowService : ISolicitaEstructuraRutaWorkflowService
    {
        private readonly ISolicitaEstructuraRutaWorkflowRepository _repository;
        private readonly IMapper _mapper;

        public SolicitaEstructuraRutaWorkflowService(
            ISolicitaEstructuraRutaWorkflowRepository repository,
            IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        /// <inheritdoc />
        public async Task<AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>> SolicitaEstructuraRutaWorkflowAsync(string defaultDbAlias)
        {
            try
            {
                var result = await _repository.SolicitaEstructuraRutaWorkflowAsync(defaultDbAlias);
                if (!result.success)
                {
                    return new AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>
                    {
                        success = false,
                        message = result.message,
                        data = null,
                        errors = result.errors
                    };
                }

                if (result.data == null)
                {
                    return new AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>
                    {
                        success = true,
                        message = result.message,
                        data = null,
                        errors = []
                    };
                }

                return new AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>
                {
                    success = true,
                    message = result.message,
                    data = _mapper.Map<List<SolicitaEstructuraRutaWorkflowDto>>(result.data),
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaEstructuraRutaWorkflow",
                    data = null,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "defaultDbAlias",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }
    }
}
