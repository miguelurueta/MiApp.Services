using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.General;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado
{
    public interface ISolicitaAutoCompleteTokenRadicadoService
    {
        /// <summary>
        /// Ejecuta la busqueda de token de radicado sobre el campo consecutivo_rad de la plantilla por defecto.
        /// </summary>
        /// <param name="parameterAutoComplete">Parametros enviados por frontend para autocomplete.</param>
        /// <param name="defaultDbAlias">Alias de base de datos proveniente de claims.</param>
        /// <returns>Resultado envuelto en AppResponses con lista de rowTomSelect.</returns>
        Task<AppResponses<List<rowTomSelect>>> ServiceSolicitaAutoCompleteTokenRadicadoAsync(
            ParameterAutoComplete parameterAutoComplete,
            string defaultDbAlias);
    }

    public sealed class SolicitaAutoCompleteTokenRadicadoService : ISolicitaAutoCompleteTokenRadicadoService
    {
        private readonly ISystemPlantillaRadicadoR _systemPlantillaRadicadoR;
        private readonly ISolicitaAutoCompleteTokenRadicadoRepository _solicitaAutoCompleteTokenRadicadoRepository;

        public SolicitaAutoCompleteTokenRadicadoService(
            ISystemPlantillaRadicadoR systemPlantillaRadicadoR,
            ISolicitaAutoCompleteTokenRadicadoRepository solicitaAutoCompleteTokenRadicadoRepository)
        {
            _systemPlantillaRadicadoR = systemPlantillaRadicadoR;
            _solicitaAutoCompleteTokenRadicadoRepository = solicitaAutoCompleteTokenRadicadoRepository;
        }

        /// <summary>Consulta coincidencias del consecutivo en la tabla entrante validada y distingue ausencia legítima de fallo del selector.</summary>
        /// <param name="parameterAutoComplete">Texto y límites actuales del autocomplete; no determinan la tabla de documentos.</param>
        /// <param name="defaultDbAlias">Alias DA resuelto por el contexto autenticado.</param>
        /// <returns>Lista compatible de tokens, incluida la lista vacía válida, o rechazo seguro con diagnóstico cuando falla la selección.</returns>
        public async Task<AppResponses<List<rowTomSelect>>> ServiceSolicitaAutoCompleteTokenRadicadoAsync(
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
                var diagnosticoPlantilla = new DatabaseOperationDiagnostics();
                var plantillaDefaultResult = await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(
                    _systemPlantillaRadicadoR, defaultDbAlias, DireccionPlantillaRadicacion.Entrante, diagnosticoPlantilla);

                if (!plantillaDefaultResult.success || plantillaDefaultResult.data is null)
                {
                    return ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<List<rowTomSelect>>(
                        plantillaDefaultResult, null, "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
                        "No fue posible validar la plantilla de radicación.");
                }

                var nombrePlantilla = plantillaDefaultResult.data.Nombre_Plantilla_Radicado;
                var repositoryResult = await _solicitaAutoCompleteTokenRadicadoRepository
                    .SolicitaAutoCompleteTokenRadicadoRepositoryAsync(
                        parameterAutoComplete,
                        nombrePlantilla,
                        defaultDbAlias);

                return repositoryResult;
            }
            catch (Exception ex)
            {
                return new AppResponses<List<rowTomSelect>>
                {
                    success = false,
                    message = "Error en ServiceSolicitaAutoCompleteTokenRadicado",
                    data = [],
                    errors = new[]
                    {
                        new AppError
                        {
                            Type = "Technical",
                            Field = "ServiceSolicitaAutoCompleteTokenRadicadoAsync",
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
