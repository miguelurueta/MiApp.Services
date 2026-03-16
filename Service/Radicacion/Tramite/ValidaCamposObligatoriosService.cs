using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidaCamposObligatoriosService
    {
        /// <summary>
        /// Valida campos obligatorios fijos y dinámicos para radicación entrante.
        /// </summary>
        /// <param name="request">Request del front con campos fijos y dinámicos.</param>
        /// <param name="defaultDbAlias">Alias de base de datos de la operación.</param>
        /// <param name="detallePlantilla">Estructura dinámica de la plantilla.</param>
        /// <returns>
        /// AppResponses con lista de ValidationError:
        /// - success=false si hay errores de validación
        /// - success=true/data=null/message=Sin resultados cuando no hay registros dinámicos
        /// - success=true/data vacía si no hay errores
        /// </returns>
        Task<AppResponses<List<ValidationError>?>> ValidaCamposObligatoriosAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla);
    }

    public sealed class ValidaCamposObligatoriosService : IValidaCamposObligatoriosService
    {
        public Task<AppResponses<List<ValidationError>?>> ValidaCamposObligatoriosAsync(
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
                    return Task.FromResult(ValidationFail(errores));
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    errores.Add(ValidationHelper.CreateError("defaultDbAlias", "DefaultDbAlias requerido", "Required", defaultDbAlias));
                    return Task.FromResult(ValidationFail(errores));
                }

                var camposEntrada = CamposRadicacionRequestMap.Build(request);

                foreach (var campo in CamposFijosRadicacionEntrante.Requeridos)
                {
                    if (!camposEntrada.TryGetValue(campo, out var value) || IsEmpty(value))
                    {
                        var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(campo, detallePlantilla);
                        errores.Add(ValidationHelper.CreateError(
                            campo,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "Required"),
                            "Required",
                            value));
                    }
                }

                var dinamicosObligatorios = (detallePlantilla ?? [])
                    .Where(x => x != null
                        && !string.IsNullOrWhiteSpace(x.Campo_Plantilla)
                        && x.Campo_Obligatorio == 1
                        && (x.Estado_Campo ?? 1) == 1)
                    .Select(x => x.Campo_Plantilla.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (var campoDinamico in dinamicosObligatorios)
                {
                    if (!camposEntrada.TryGetValue(campoDinamico, out var value) || IsEmpty(value))
                    {
                        var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(campoDinamico, detallePlantilla);
                        errores.Add(ValidationHelper.CreateError(
                            campoDinamico,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "Required"),
                            "Required",
                            value));
                    }
                }

                if (errores.Count > 0)
                {
                    return Task.FromResult(ValidationFail(errores));
                }

                if (detallePlantilla == null || detallePlantilla.Count == 0)
                {
                    return Task.FromResult(new AppResponses<List<ValidationError>?>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null
                    });
                }

                return Task.FromResult(new AppResponses<List<ValidationError>?>
                {
                    success = true,
                    message = "OK",
                    errors = [],
                    data = []
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AppResponses<List<ValidationError>?>
                {
                    success = false,
                    message = "Error validando campos obligatorios",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ValidaCamposObligatorios",
                            Message = ex.Message,
                            Type = "Technical"
                        }
                    ],
                    data = []
                });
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

        private static bool IsEmpty(object? value)
        {
            if (value == null)
            {
                return true;
            }

            if (value is string text)
            {
                return string.IsNullOrWhiteSpace(text);
            }

            if (value is int intValue)
            {
                return intValue <= 0;
            }

            if (value is long longValue)
            {
                return longValue <= 0;
            }

            if (value is null)
            {
                return true;
            }

            return false;
        }
    }
}
