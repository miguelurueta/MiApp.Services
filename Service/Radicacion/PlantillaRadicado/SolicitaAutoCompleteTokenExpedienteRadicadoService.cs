using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado
{
    public interface ISolicitaAutoCompleteTokenExpedienteRadicadoService
    {
        /// <summary>
        /// Ejecuta la busqueda de autocomplete de expediente en la tabla expediente_archivo.
        /// </summary>
        /// <param name="parameterAutoComplete">Parametros enviados por frontend.</param>
        /// <param name="defaultDbAlias">Alias de base de datos proveniente del token (claim defaulalias).</param>
        /// <returns>Resultado AppResponses con lista de rowTomSelect.</returns>
        Task<AppResponses<List<rowTomSelect>>> ServiceSolicitaAutoCompleteTokenExpedienteRadicadoAsync(
            ParameterAutoComplete parameterAutoComplete,
            string defaultDbAlias);
    }

    public sealed class SolicitaAutoCompleteTokenExpedienteRadicadoService : ISolicitaAutoCompleteTokenExpedienteRadicadoService
    {
        private readonly ISolicitaAutoCompleteTokenExpedienteRadicadoRepository _repository;

        public SolicitaAutoCompleteTokenExpedienteRadicadoService(
            ISolicitaAutoCompleteTokenExpedienteRadicadoRepository repository)
        {
            _repository = repository;
        }

        /// <inheritdoc />
        public async Task<AppResponses<List<rowTomSelect>>> ServiceSolicitaAutoCompleteTokenExpedienteRadicadoAsync(
            ParameterAutoComplete parameterAutoComplete,
            string defaultDbAlias)
        {
            try
            {
                if (parameterAutoComplete == null)
                {
                    return Validation("ParameterAutoComplete", "ParameterAutoComplete requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                return await _repository.SolicitaAutoCompleteTokenExpedienteRadicadoRepositoryAsync(
                    parameterAutoComplete,
                    defaultDbAlias);
            }
            catch (Exception ex)
            {
                return new AppResponses<List<rowTomSelect>>
                {
                    success = false,
                    message = "Error en ServiceSolicitaAutoCompleteTokenExpedienteRadicado",
                    data = [],
                    errors = new[]
                    {
                        new AppError
                        {
                            Type = "Technical",
                            Field = "ServiceSolicitaAutoCompleteTokenExpedienteRadicadoAsync",
                            Message = ex.Message
                        }
                    }
                };
            }
        }

        private static AppResponses<List<rowTomSelect>> Validation(string field, string message)
        {
            return new AppResponses<List<rowTomSelect>>
            {
                success = false,
                message = message,
                data = [],
                errors = new[]
                {
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                }
            };
        }
    }
}
