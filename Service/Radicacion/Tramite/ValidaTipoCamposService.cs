using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.Tramite;
using System.Globalization;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidaTipoCamposService
    {
        /// <summary>
        /// Valida compatibilidad de tipo de dato para campos fijos y dinámicos de radicación.
        /// </summary>
        /// <param name="request">Request de radicación entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Detalle de plantilla con campos dinámicos.</param>
        /// <returns>AppResponses con errores de tipo incompatibles.</returns>
        Task<AppResponses<List<ValidationError>?>> ValidaTipoCamposAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla);
    }

    public sealed class ValidaTipoCamposService : IValidaTipoCamposService
    {
        private readonly IValidaTipoCamposRepository _repository;

        public ValidaTipoCamposService(IValidaTipoCamposRepository repository)
        {
            _repository = repository;
        }

        /// <summary>
        /// Ejecuta validación de compatibilidad entre valor recibido y tipo de columna de plantilla.
        /// </summary>
        /// <param name="request">Request de radicación entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Campos dinámicos de plantilla.</param>
        /// <returns>AppResponses con errores de validación de tipo o respuesta satisfactoria.</returns>
        public async Task<AppResponses<List<ValidationError>?>> ValidaTipoCamposAsync(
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

                var tiposResult = await _repository.SolicitaTiposCamposAsync(
                    request.IdPlantilla,
                    defaultDbAlias,
                    detallePlantilla);

                if (!tiposResult.success)
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = false,
                        message = tiposResult.message,
                        errors = tiposResult.errors,
                        data = []
                    };
                }

                if (tiposResult.data == null || tiposResult.data.Count == 0)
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

                    if (!tiposResult.data.TryGetValue(campo.Key, out var tipoCampo) || string.IsNullOrWhiteSpace(tipoCampo))
                    {
                        continue;
                    }

                    var valor = campo.Value?.ToString() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(valor))
                    {
                        continue;
                    }

                    if (!EsCompatibleConTipo(valor, tipoCampo))
                    {
                        var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(campo.Key, detallePlantilla);
                        errores.Add(ValidationHelper.CreateError(
                            campo.Key,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "InvalidType"),
                            "InvalidType",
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
                    message = "Error validando tipo de campos",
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

        private static bool EsCompatibleConTipo(string valor, string tipoCampo)
        {
            var tipo = tipoCampo.Trim().ToLowerInvariant();
            switch (tipo)
            {
                case "tinyint":
                case "smallint":
                case "mediumint":
                case "int":
                case "integer":
                case "bigint":
                    return long.TryParse(valor, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
                        || long.TryParse(valor, NumberStyles.Integer, CultureInfo.CurrentCulture, out _);

                case "decimal":
                case "numeric":
                case "float":
                case "double":
                case "real":
                    return decimal.TryParse(valor, NumberStyles.Number, CultureInfo.InvariantCulture, out _)
                        || decimal.TryParse(valor, NumberStyles.Number, CultureInfo.CurrentCulture, out _);

                case "date":
                    return DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                        || DateTime.TryParse(valor, CultureInfo.CurrentCulture, DateTimeStyles.None, out _);

                case "datetime":
                case "timestamp":
                    return DateTime.TryParse(valor, CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                        || DateTime.TryParse(valor, CultureInfo.CurrentCulture, DateTimeStyles.None, out _);

                case "time":
                    return TimeSpan.TryParse(valor, CultureInfo.InvariantCulture, out _)
                        || TimeSpan.TryParse(valor, CultureInfo.CurrentCulture, out _);

                case "bit":
                case "bool":
                case "boolean":
                    return valor == "0"
                        || valor == "1"
                        || bool.TryParse(valor, out _)
                        || string.Equals(valor, "si", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(valor, "no", StringComparison.OrdinalIgnoreCase);

                case "char":
                case "varchar":
                case "tinytext":
                case "text":
                case "mediumtext":
                case "longtext":
                case "enum":
                case "set":
                case "json":
                    return true;
            }

            return true;
        }
    }
}
