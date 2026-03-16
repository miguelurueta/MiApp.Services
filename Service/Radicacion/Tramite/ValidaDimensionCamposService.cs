using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidaDimensionCamposService
    {
        /// <summary>
        /// Valida que los campos fijos y dinamicos no excedan la longitud permitida por plantilla.
        /// </summary>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Detalle de campos dinamicos de plantilla.</param>
        /// <returns>AppResponses con errores de validacion de dimension.</returns>
        Task<AppResponses<List<ValidationError>?>> ValidaDimensionCamposAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla);
    }

    public sealed class ValidaDimensionCamposService : IValidaDimensionCamposService
    {
        private readonly IValidaDimensionCamposRepository _repository;

        public ValidaDimensionCamposService(IValidaDimensionCamposRepository repository)
        {
            _repository = repository;
        }

        /// <summary>
        /// Ejecuta la validacion de longitud sobre campos recibidos del front.
        /// </summary>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Detalle de campos dinamicos.</param>
        /// <returns>AppResponses con errores de validacion o respuesta satisfactoria.</returns>
        public async Task<AppResponses<List<ValidationError>?>> ValidaDimensionCamposAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla)
        {
            try
            {
                var errores = new List<ValidationError>();

                if (request == null)
                {
                    errores.Add(ValidationHelper.CreateError("request", "Request requerido", "Required", null));
                    return ValidationFail(errores);
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    errores.Add(ValidationHelper.CreateError("defaultDbAlias", "DefaultDbAlias requerido", "Required", defaultDbAlias));
                    return ValidationFail(errores);
                }

                if (request.IdPlantilla <= 0)
                {
                    errores.Add(ValidationHelper.CreateError("IdPlantilla", "IdPlantilla requerido", "Required", request.IdPlantilla));
                    return ValidationFail(errores);
                }

                var longitudesResult = await _repository.SolicitaLongitudesCamposAsync(
                    request.IdPlantilla,
                    defaultDbAlias,
                    detallePlantilla);

                if (!longitudesResult.success)
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = false,
                        message = longitudesResult.message,
                        errors = longitudesResult.errors,
                        data = []
                    };
                }

                if (longitudesResult.data == null || longitudesResult.data.Count == 0)
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null
                    };
                }

                var camposEntrada = CamposRadicacionRequestMap.Build(request);
                var camposPermitidos = new HashSet<string>(CamposFijosRadicacionEntrante.Todos, StringComparer.OrdinalIgnoreCase);
                foreach (var campoDinamico in detallePlantilla ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(campoDinamico?.Campo_Plantilla))
                    {
                        camposPermitidos.Add(campoDinamico.Campo_Plantilla.Trim());
                    }
                }

                foreach (var campo in camposEntrada)
                {
                    if (!camposPermitidos.Contains(campo.Key))
                    {
                        continue;
                    }

                    if (!longitudesResult.data.TryGetValue(campo.Key, out var maxLength) || maxLength <= 0)
                    {
                        continue;
                    }

                    var valor = campo.Value?.ToString() ?? string.Empty;
                    if (valor.Length > maxLength)
                    {
                        var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(campo.Key, detallePlantilla);
                        errores.Add(ValidationHelper.CreateError(
                            campo.Key,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "MaxLength"),
                            "MaxLength",
                            valor));
                    }
                }

                if (errores.Count > 0)
                {
                    return ValidationFail(errores);
                }

                return new AppResponses<List<ValidationError>?>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ValidationError>?>
                {
                    success = false,
                    message = "Error validando dimension de campos",
                    errors =
                    [
                        new AppError
                        {
                            Field = "IdTipoTramite",
                            Message = ex.Message,
                            Type = "Technical"
                        }
                    ],
                    data = []
                };
            }
        }

        private static AppResponses<List<ValidationError>?> ValidationFail(List<ValidationError> errores)
        {
            return new AppResponses<List<ValidationError>?>
            {
                success = false,
                message = "Validacion fallida",
                errors = errores.Cast<object>().ToArray(),
                data = errores
            };
        }

    }
}
