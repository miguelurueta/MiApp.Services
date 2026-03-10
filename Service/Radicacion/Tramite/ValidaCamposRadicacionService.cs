using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidaCamposRadicacionService
    {
        /// <summary>
        /// Orquesta la validacion de campos obligatorios, dimension y unicos para radicacion entrante.
        /// </summary>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="detallePlantilla">Campos dinamicos de la plantilla.</param>
        /// <returns>AppResponses con errores de validacion consolidados.</returns>
        Task<AppResponses<List<ValidationError>?>> ValidaCamposRadicacionAsync(
            string defaultDbAlias,
            RegistrarRadicacionEntranteRequestDto request,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla);
    }

    public sealed class ValidaCamposRadicacionService : IValidaCamposRadicacionService
    {
        private readonly IValidaCamposObligatoriosService _validaCamposObligatoriosService;
        private readonly IValidaDimensionCamposService _validaDimensionCamposService;
        private readonly IValidaCamposDinamicosUnicosRadicacionService _validaCamposDinamicosUnicosRadicacionService;
        private readonly IValidaTipoCamposService _validaTipoCamposService;

        public ValidaCamposRadicacionService(
            IValidaCamposObligatoriosService validaCamposObligatoriosService,
            IValidaDimensionCamposService validaDimensionCamposService,
            IValidaCamposDinamicosUnicosRadicacionService validaCamposDinamicosUnicosRadicacionService,
            IValidaTipoCamposService validaTipoCamposService)
        {
            _validaCamposObligatoriosService = validaCamposObligatoriosService;
            _validaDimensionCamposService = validaDimensionCamposService;
            _validaCamposDinamicosUnicosRadicacionService = validaCamposDinamicosUnicosRadicacionService;
            _validaTipoCamposService = validaTipoCamposService;
        }

        /// <summary>
        /// Ejecuta las validaciones de campos de radicacion y retorna una respuesta consolidada.
        /// </summary>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="detallePlantilla">Campos dinamicos de la plantilla.</param>
        /// <returns>AppResponses con errores consolidados o estado satisfactorio.</returns>
        public async Task<AppResponses<List<ValidationError>?>> ValidaCamposRadicacionAsync(
            string defaultDbAlias,
            RegistrarRadicacionEntranteRequestDto request,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla)
        {
            try
            {
                var errores = new List<ValidationError>();
                var respuestas = new[]
                {
                    await _validaCamposObligatoriosService.ValidaCamposObligatoriosAsync(request, defaultDbAlias, detallePlantilla),
                    await _validaDimensionCamposService.ValidaDimensionCamposAsync(request, defaultDbAlias, detallePlantilla),
                    await _validaCamposDinamicosUnicosRadicacionService.ValidaCamposDinamicosUnicosRadicacionAsync(request, defaultDbAlias, detallePlantilla),
                    await _validaTipoCamposService.ValidaTipoCamposAsync(request, defaultDbAlias, detallePlantilla)
                };

                var successCount = 0;
                foreach (var respuesta in respuestas)
                {
                    if (respuesta.success)
                    {
                        successCount++;
                        continue;
                    }

                    if (respuesta.data != null && respuesta.data.Count > 0)
                    {
                        errores.AddRange(respuesta.data);
                        continue;
                    }

                    if (respuesta.errors != null && respuesta.errors.Length > 0)
                    {
                        foreach (var error in respuesta.errors)
                        {
                            if (error is ValidationError validationError)
                            {
                                errores.Add(validationError);
                            }
                            else if (error is AppError appError)
                            {
                                errores.Add(ValidationHelper.CreateError(
                                    appError.Field ?? "IdTipoTramite",
                                    appError.Message,
                                    appError.Type,
                                    null));
                            }
                        }
                    }
                }

                if (errores.Count > 0)
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = false,
                        message = "Validacion fallida",
                        errors = errores.Cast<object>().ToArray(),
                        data = errores
                    };
                }

                if (successCount == respuestas.Length && respuestas.All(r =>
                    string.Equals(r.message, "Sin resultados", StringComparison.OrdinalIgnoreCase)))
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = null
                    };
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
                    message = "Error validando campos de radicacion",
                    errors =
                    [
                        new AppError
                        {
                            Field = "IdTipoTramite",
                            Message = ex.Message,
                            Type = "Exception"
                        }
                    ],
                    data = []
                };
            }
        }
    }
}
