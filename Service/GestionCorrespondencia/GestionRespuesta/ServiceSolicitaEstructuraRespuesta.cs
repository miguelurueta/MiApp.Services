using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta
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
                var meta = result.meta ?? new AppMeta();
                meta.Status ??= (result.data != null && result.data.Count > 0) ? "success" : "empty";

                if (!result.success)
                {
                    return new AppResponses<List<RaRespuestaRadicado>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        meta = result.meta,
                        errors = result.errors
                    };
                }

                return new AppResponses<List<RaRespuestaRadicado>>
                {
                    success = true,
                    message = result.message,
                    data = result.data ?? [],
                    meta = meta,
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


