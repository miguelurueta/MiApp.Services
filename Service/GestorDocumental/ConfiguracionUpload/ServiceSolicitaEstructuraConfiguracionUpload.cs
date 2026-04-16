using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ConfiguracionUpload;
using MiApp.Repository.Repositorio.GestorDocumental.ConfiguracionUpload;

namespace MiApp.Services.Service.GestorDocumental.ConfiguracionUpload
{
    public interface IServiceSolicitaEstructuraConfiguracionUpload
    {
        Task<AppResponses<List<RaConfiguracionUploadModel>>> SolicitaEstructuraConfiguracionUploadNameProcesoAsync(string nameProceso, string defaultDbAlias);
    }

    public sealed class ServiceSolicitaEstructuraConfiguracionUpload : IServiceSolicitaEstructuraConfiguracionUpload
    {
        private readonly ISolicitaEstructuraConfiguracionUploadNameProcesoRepository _repository;

        public ServiceSolicitaEstructuraConfiguracionUpload(ISolicitaEstructuraConfiguracionUploadNameProcesoRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<RaConfiguracionUploadModel>>> SolicitaEstructuraConfiguracionUploadNameProcesoAsync(string nameProceso, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (string.IsNullOrWhiteSpace(nameProceso))
                {
                    return Validation("nameProceso", "NameProceso requerido");
                }

                var result = await _repository.SolicitaEstructuraConfiguracionUploadNameProcesoAsync(nameProceso.Trim(), defaultDbAlias.Trim());
                if (!result.success)
                {
                    return new AppResponses<List<RaConfiguracionUploadModel>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        errors = result.errors
                    };
                }

                return new AppResponses<List<RaConfiguracionUploadModel>>
                {
                    success = true,
                    message = result.message,
                    data = result.data ?? [],
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<RaConfiguracionUploadModel>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaEstructuraConfiguracionUploadNameProceso",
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

        private static AppResponses<List<RaConfiguracionUploadModel>> Validation(string field, string message)
        {
            return new AppResponses<List<RaConfiguracionUploadModel>>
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
