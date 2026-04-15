using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia;
using MiApp.Repository.Repositorio.GestionCorrespondencia;

namespace MiApp.Services.Service.GestorDocumental
{
    public interface IServiceSolicitaEstructuraRespuesta
    {
        Task<AppResponses<List<RaRespuestaRadicado>>> SolicitaEstructuraRespuestaIdTareaAsync(long idTareaWf, string defaultDbAlias);
    }

    public sealed class ServiceSolicitaEstructuraRespuesta : IServiceSolicitaEstructuraRespuesta
    {
        private readonly ISolicitaEstructuraRespuestaIdTareaRepository _repository;

        public ServiceSolicitaEstructuraRespuesta(ISolicitaEstructuraRespuestaIdTareaRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<RaRespuestaRadicado>>> SolicitaEstructuraRespuestaIdTareaAsync(long idTareaWf, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                var result = await _repository.SolicitaEstructuraRespuestaIdTareaAsync(idTareaWf, defaultDbAlias.Trim());
                if (!result.success)
                {
                    return new AppResponses<List<RaRespuestaRadicado>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        errors = result.errors
                    };
                }

                return new AppResponses<List<RaRespuestaRadicado>>
                {
                    success = true,
                    message = result.message,
                    data = result.data ?? [],
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<RaRespuestaRadicado>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaEstructuraRespuestaIdTarea",
                    data = [],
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

        private static AppResponses<List<RaRespuestaRadicado>> Validation(string field, string message)
        {
            return new AppResponses<List<RaRespuestaRadicado>>
            {
                success = false,
                message = message,
                data = [],
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}
