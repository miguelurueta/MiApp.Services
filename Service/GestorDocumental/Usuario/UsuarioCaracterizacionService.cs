using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.usuario;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.GestorDocumental.usuario;


namespace MiApp.Services.Service.GestorDocumental.Usuario
{
    public interface IUsuarioCaracterizacionService {
        Task<AppResponses<List<UsuarioCaracterizacionDto>>> ObtenerCaracterizacionUsuariosAsync(string defaultDbAlias, int idRemitDestInterno);
    }
    public class UsuarioCaracterizacionService: IUsuarioCaracterizacionService
    {
        private readonly IUsuarioCaracterizacionRepository _repository;
        private readonly IMapper _mapper;
        public UsuarioCaracterizacionService(IUsuarioCaracterizacionRepository repository, IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponses<List<UsuarioCaracterizacionDto>>> ObtenerCaracterizacionUsuariosAsync(string defaultDbAlias, int idRemitDestInterno)
        {
            try
            {
                var rawResult = await _repository.SolicitaCaracterizacionDestinatarioInterno(defaultDbAlias, idRemitDestInterno);

                if (!rawResult.success || rawResult.data == null)
                {
                    return new AppResponses<List<UsuarioCaracterizacionDto>>
                    {
                        success = false,
                        message = rawResult.message,
                        errors = rawResult.errors,
                        data = new List<UsuarioCaracterizacionDto>()
                    };
                }

                var dtoList = _mapper.Map<List<UsuarioCaracterizacionDto>>(rawResult.data);

                return new AppResponses<List<UsuarioCaracterizacionDto>>
                {
                    success = true,
                    message = "OK",
                    data = dtoList,
                    errors = []
                };
            }
            catch (Exception ex) {
                return new AppResponses<List<UsuarioCaracterizacionDto>>
                {
                    success = false,
                    message = "Error inesperado al obtener caracterización de usuarios",
                    errors = new[] {
                        new AppError {
                            Message ="Error inesperado al obtener caracterización de usuarios : " + ex.Message,
                            Type="expetion",
                            Field=""
                        }
                    },
                    data = new List<UsuarioCaracterizacionDto>()
                };
            }
        }
    }
}
