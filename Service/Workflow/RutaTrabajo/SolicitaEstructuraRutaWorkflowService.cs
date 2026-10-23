using MiApp.Repository.Repositorio.DataAccess;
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

        Task<AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>> SolicitaEstructuraRutaWorkflowAsync(string defaultDbAlias, DatabaseOperationDiagnostics? diagnostic);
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
            => await SolicitaEstructuraRutaWorkflowAsync(defaultDbAlias, null);

        public async Task<AppResponses<List<SolicitaEstructuraRutaWorkflowDto>?>> SolicitaEstructuraRutaWorkflowAsync(string defaultDbAlias, DatabaseOperationDiagnostics? diagnostic)
        {
            try
            {
                var result = diagnostic == null
                    ? await _repository.SolicitaEstructuraRutaWorkflowAsync(defaultDbAlias)
                    : await _repository.SolicitaEstructuraRutaWorkflowAsync(defaultDbAlias, diagnostic);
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
                diagnostic?.Capture("read-wf-route", ex);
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
