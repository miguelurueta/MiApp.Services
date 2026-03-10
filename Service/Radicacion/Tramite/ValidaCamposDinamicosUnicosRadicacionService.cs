using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IValidaCamposDinamicosUnicosRadicacionService
    {
        /// <summary>
        /// Valida que los campos dinamicos unicos no esten ya registrados.
        /// </summary>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Campos dinamicos de la plantilla.</param>
        /// <returns>AppResponses con ValidationError cuando hay duplicados.</returns>
        Task<AppResponses<List<ValidationError>?>> ValidaCamposDinamicosUnicosRadicacionAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla);
    }

    public sealed class ValidaCamposDinamicosUnicosRadicacionService : IValidaCamposDinamicosUnicosRadicacionService
    {
        private readonly IValidaCamposDinamicosUnicosRadicacionRepository _repository;

        public ValidaCamposDinamicosUnicosRadicacionService(
            IValidaCamposDinamicosUnicosRadicacionRepository repository)
        {
            _repository = repository;
        }

        /// <summary>
        /// Orquesta la validacion de unicidad para campos dinamicos.
        /// </summary>
        /// <param name="request">Request de radicacion entrante.</param>
        /// <param name="defaultDbAlias">Alias de base de datos.</param>
        /// <param name="detallePlantilla">Campos dinamicos de la plantilla.</param>
        /// <returns>AppResponses de validacion de unicidad.</returns>
        public async Task<AppResponses<List<ValidationError>?>> ValidaCamposDinamicosUnicosRadicacionAsync(
            RegistrarRadicacionEntranteRequestDto request,
            string defaultDbAlias,
            IReadOnlyCollection<DetallePlantillaRadicado> detallePlantilla)
        {
            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (request.IdPlantilla <= 0)
                {
                    return Validation("IdPlantilla", "IdPlantilla requerido");
                }

                var camposUnicos = (detallePlantilla ?? [])
                    .Where(c => c != null
                        && !string.IsNullOrWhiteSpace(c.Campo_Plantilla)
                        && (c.Estado_Campo ?? 1) == 1
                        && (
                            string.Equals(c.Comportamiento_Campo?.Trim(), "UNICO", StringComparison.OrdinalIgnoreCase)
                            || c.Comportamiento_Campo?.IndexOf("UNICO", StringComparison.OrdinalIgnoreCase) >= 0
                            || c.TagSesion?.IndexOf("UNICO", StringComparison.OrdinalIgnoreCase) >= 0
                        ))
                    .Select(c => c.Campo_Plantilla.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                if (camposUnicos.Count == 0)
                {
                    return NoResults();
                }

                var camposEntrada = (request.Campos ?? [])
                    .Where(c => c != null
                        && !string.IsNullOrWhiteSpace(c.NombreCampo)
                        && !string.IsNullOrWhiteSpace(c.Valor))
                    .ToDictionary(
                        c => c.NombreCampo.Trim(),
                        c => c.Valor.Trim(),
                        StringComparer.OrdinalIgnoreCase);

                var valoresUnicos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var campoUnico in camposUnicos)
                {
                    if (camposEntrada.TryGetValue(campoUnico, out var valor) && !string.IsNullOrWhiteSpace(valor))
                    {
                        valoresUnicos[campoUnico] = valor;
                    }
                }

                if (valoresUnicos.Count == 0)
                {
                    return NoResults();
                }

                var consulta = await _repository.SolicitaCoincidenciasCamposUnicosAsync(
                    request.IdPlantilla,
                    defaultDbAlias,
                    valoresUnicos);

                if (!consulta.success)
                {
                    return new AppResponses<List<ValidationError>?>
                    {
                        success = false,
                        message = consulta.message,
                        errors = consulta.errors,
                        data = []
                    };
                }

                if (consulta.data == null || consulta.data.Count == 0)
                {
                    return NoResults();
                }

                var errores = new List<ValidationError>();
                foreach (var item in consulta.data)
                {
                    var valor = valoresUnicos.TryGetValue(item.Key, out var valorCampo) ? valorCampo : string.Empty;
                    var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(item.Key, detallePlantilla);
                    errores.Add(ValidationHelper.CreateError(
                        item.Key,
                        AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "Unique"),
                        "Unique",
                        valor));
                }

                return new AppResponses<List<ValidationError>?>
                {
                    success = false,
                    message = "Validacion fallida",
                    errors = errores.Cast<object>().ToArray(),
                    data = errores
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<List<ValidationError>?>
                {
                    success = false,
                    message = "Error validando campos dinamicos unicos",
                    errors =
                    [
                        new MiApp.DTOs.DTOs.Errors.AppError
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

        private static AppResponses<List<ValidationError>?> NoResults()
        {
            return new AppResponses<List<ValidationError>?>
            {
                success = true,
                message = "Sin resultados",
                errors = [],
                data = null
            };
        }

        private static AppResponses<List<ValidationError>?> Validation(string field, string message)
        {
            return new AppResponses<List<ValidationError>?>
            {
                success = false,
                message = message,
                errors =
                [
                    new MiApp.DTOs.DTOs.Errors.AppError
                    {
                        Field = field,
                        Message = message,
                        Type = "Validation"
                    }
                ],
                data = []
            };
        }
    }
}
