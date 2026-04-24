using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestionCorrespondencia.PlantillaValidacion.SolicitaCorreoElectronicoRemitente;

namespace MiApp.Services.Service.GestionCorrespondencia.PlantillaValidacion.SolicitaCorreoElectronicoRemitente
{
    public interface IServiceSolicitaCorreoElectronicoRemitente
    {
        Task<AppResponses<string>> SolicitaCorreoElectronicoRemitenteAsync(
            long idPlantillaRadicado,
            long idDestinatarioExterno,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaCorreoElectronicoRemitente : IServiceSolicitaCorreoElectronicoRemitente
    {
        private readonly ISolicitaCorreoElectronicoRemitenteRepository _repository;

        public ServiceSolicitaCorreoElectronicoRemitente(ISolicitaCorreoElectronicoRemitenteRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<string>> SolicitaCorreoElectronicoRemitenteAsync(
            long idPlantillaRadicado,
            long idDestinatarioExterno,
            string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (idPlantillaRadicado <= 0)
                {
                    return Validation("idPlantillaRadicado", "IdPlantillaRadicado requerido");
                }

                if (idDestinatarioExterno <= 0)
                {
                    return Validation("idDestinatarioExterno", "IdDestinatarioExterno requerido");
                }

                var repoResult = await _repository.SolicitaCorreoElectronicoRemitenteAsync(
                    idPlantillaRadicado,
                    idDestinatarioExterno,
                    defaultDbAlias.Trim());

                var meta = repoResult.meta ?? new AppMeta();
                meta.Status ??= (!string.IsNullOrWhiteSpace(repoResult.data)) ? "success" : "empty";

                if (!repoResult.success)
                {
                    meta.Status = "error";
                    return new AppResponses<string>
                    {
                        success = false,
                        message = repoResult.message,
                        data = string.Empty,
                        meta = meta,
                        errors = repoResult.errors
                    };
                }

                return new AppResponses<string>
                {
                    success = true,
                    message = repoResult.message,
                    data = repoResult.data ?? string.Empty,
                    meta = meta,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<string>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaCorreoElectronicoRemitente",
                    data = string.Empty,
                    meta = new AppMeta { Status = "error" },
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

        private static AppResponses<string> Validation(string field, string message)
        {
            return new AppResponses<string>
            {
                success = false,
                message = message,
                data = string.Empty,
                meta = new AppMeta { Status = "error" },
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

