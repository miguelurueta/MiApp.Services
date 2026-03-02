using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IFlujosRelacionadosTramiteService
    {
        Task<AppResponses<List<serviceIlistdrow>>> ObtenerFlujosRelacionadosTramiteAsync(string defaultDbAlias, int idTipoDocEntrante);
    }

    public class FlujosRelacionadosTramiteService : IFlujosRelacionadosTramiteService
    {
        private readonly IFlujosRelacionadosTramiteRepository _repository;
        private readonly IMapper _mapper;

        public FlujosRelacionadosTramiteService(IFlujosRelacionadosTramiteRepository repository, IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponses<List<serviceIlistdrow>>> ObtenerFlujosRelacionadosTramiteAsync(string defaultDbAlias, int idTipoDocEntrante)
        {
            try
            {
                var rawResult = await _repository.SolicitaListaflujosRelacionadosTramite(defaultDbAlias, idTipoDocEntrante);

                if (!rawResult.success || rawResult.data == null)
                {
                    return new AppResponses<List<serviceIlistdrow>>
                    {
                        success = false,
                        message = rawResult.message,
                        errors = rawResult.errors,
                        data = new List<serviceIlistdrow>()
                    };
                }

                var dtoList = _mapper.Map<List<serviceIlistdrow>>(rawResult.data);

                return new AppResponses<List<serviceIlistdrow>>
                {
                    success = true,
                    message = "OK",
                    data = dtoList,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<serviceIlistdrow>>
                {
                    success = false,
                    message = "Error inesperado al obtener flujos relacionados",
                    errors = new[]
                    {
                        new AppError
                        {
                            Type ="Exception general",
                            Message=ex.Message,
                        }
                    },
                    data = new List<serviceIlistdrow>()
                };
            }
        }
    }

}
