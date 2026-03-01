using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;


namespace MiApp.Services.Service.Radicacion.PlantillaRadicado
{
    public interface ICamposDinamicosPlantillaService
    {
        Task<AppResponses<List<ReturnAutoComplete>>> ServiceSolicitaAutoCompleteCamposDinamicos(ParameterAutoComplete parameterAutoComplete);
    }

    public class CamposDinamicosPlantillaService : ICamposDinamicosPlantillaService
    {
        private readonly ICamposDinamicosPlantillaRepository _repository;
        private readonly IMapper _mapper;

        public CamposDinamicosPlantillaService(ICamposDinamicosPlantillaRepository repository, IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponses<List<ReturnAutoComplete>>> ServiceSolicitaAutoCompleteCamposDinamicos(ParameterAutoComplete parameterAutoComplete)
        {
            try
            {
                var rawResult = await _repository.SolicitaAutoCompleteCampos(parameterAutoComplete);

                if (!rawResult.success || rawResult.data == null)
                {
                    return new AppResponses<List<ReturnAutoComplete>>
                    {
                        success = false,
                        message = rawResult.message,
                        errors = rawResult.errors,
                        data = new List<ReturnAutoComplete>()
                    };
                }

                var dtoList = _mapper.Map<List<ReturnAutoComplete>>(rawResult.data);

                return new AppResponses<List<ReturnAutoComplete>>
                {
                    success = true,
                    message = "OK",
                    data = dtoList,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ReturnAutoComplete>>
                {
                    success = false,
                    message = "Error inesperado en el servicio",
                    errors = new[]
                    {
                        new AppError{
                            Type="Error general",
                            Message=ex.Message,
                            Field=ex.GetType().Name
                        }
                    } ,
                    data = new List<ReturnAutoComplete>()
                };
            }
        }
    }

}
