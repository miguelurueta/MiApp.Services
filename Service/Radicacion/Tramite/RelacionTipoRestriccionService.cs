using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRelacionTipoRestriccionService
    {
        Task<AppResponses<CDeRelacionEstadoRetriccionD>> ServiceSolicitaEstructuraRelacionTipoRestriccion(int idTipoTramite, string defaultDbAlias);
    }

    public class RelacionTipoRestriccionService : IRelacionTipoRestriccionService
    {
        private readonly IRaRestriRelacionTramiteR _repository;
        private readonly IMapper _mapper;

        public RelacionTipoRestriccionService(IRaRestriRelacionTramiteR repository, IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponses<CDeRelacionEstadoRetriccionD>> ServiceSolicitaEstructuraRelacionTipoRestriccion(int idTipoTramite, string defaultDbAlias)
        {
            try
            {
                var rawResult = await _repository.SolicitaEstructuraRelacionTipoRestriccion(idTipoTramite, defaultDbAlias);
                if (!rawResult.success || rawResult.data == null)
                {
                    return new AppResponses<CDeRelacionEstadoRetriccionD>
                    {
                        success = false,
                        message = rawResult.message,
                        errors = rawResult.errors,
                        data = null
                    };
                }
                var dto = _mapper.Map<CDeRelacionEstadoRetriccionD>(rawResult.data);
                return new AppResponses<CDeRelacionEstadoRetriccionD>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = dto
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<CDeRelacionEstadoRetriccionD>
                {
                    success = false,
                    message = "Error inesperado en el servicio",
                    errors = new[]
                {
                    new AppError { Type = "Technical", Message = "Error inesperado en el servicio" + ex.Message }
                },
                    data = null
                };
            }
        }
    }

}
