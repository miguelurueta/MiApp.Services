using AutoMapper;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Repository.ErrorController;
using MiApp.Services.Service.Usuario;


namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IAutoCompleteDestinatarioRestriccionService
    {
        Task<AppResponse<List<rowTomSelect>>> ServiceSolicitaAutoCompleteDestinatarioRestriccion(parameterRestricionDestinatario param, int idUsuarioGestionRadicado, string defaultDbAlias);
    }

    public class AutoCompleteDestinatarioRestriccionService : IAutoCompleteDestinatarioRestriccionService
    {
        private readonly IRemitDestInternoR _repository;
        private readonly IMapper _mapper;

        public AutoCompleteDestinatarioRestriccionService(IRemitDestInternoR repository, IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponse<List<rowTomSelect>>> ServiceSolicitaAutoCompleteDestinatarioRestriccion(parameterRestricionDestinatario param, int idUsuarioGestionRadicado, string defaultDbAlias)
        {
            try
            {
                var rawResult = await _repository.SolicitaAutoCompleteDestinatarioRestriccion(param, idUsuarioGestionRadicado, defaultDbAlias);

                if (!rawResult.Success || rawResult.Data == null)
                {
                    return new AppResponse<List<rowTomSelect>>
                    {
                        Success = false,
                        Message = rawResult.Message,
                        ErrorMessage = rawResult.ErrorMessage,
                        Data = new List<rowTomSelect>()
                    };
                }

                var dtoList = _mapper.Map<List<rowTomSelect>>(rawResult.Data);

                return new AppResponse<List<rowTomSelect>>
                {
                    Success = true,
                    Message = "OK",
                    Data = dtoList
                };
            }
            catch (Exception ex)
            {
                return new AppResponse<List<rowTomSelect>>
                {
                    Success = false,
                    Message = "Error inesperado en el servicio",
                    ErrorMessage = ex.Message,
                    Data = new List<rowTomSelect>()
                };
            }
        }
    }

}
