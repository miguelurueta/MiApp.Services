using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.ErrorController;
using MiApp.Services.Service.Radicacion.Tramite;
using System.Globalization;
using System.Text.RegularExpressions;
using RelacionCamposRutaWorklflowModel = MiApp.Models.Models.Radicacion.RelacionCamposRutaWorklflow.RelacionCamposRutaWorklflow;

namespace MiApp.Services.Service.Radicacion.RelacionCamposRutaWorklflow
{
    /// <summary>
    /// Valida en memoria los valores de radicacion asignados a la relacion de campos plantilla-ruta workflow.
    /// </summary>
    public interface IValidaDatosRadicacionTareaWorkflowService
    {
        /// <summary>
        /// Evalua restricciones minimas de formato, longitud y obligatoriedad declarada sobre la estructura de relacion.
        /// </summary>
        /// <param name="relaciones">Lista de relaciones plantilla-ruta con <c>DatoCampoPlantilla</c> ya asignado.</param>
        /// <returns>
        /// <c>success=true</c> cuando no hay errores o la lista no contiene elementos.
        /// <c>success=false</c> con el detalle de errores cuando una o mas validaciones fallan.
        /// <c>success=false</c> con error tecnico cuando ocurre una excepcion no controlada.
        /// </returns>
        Task<AppResponses<List<ValidationError>?>> ValidaDatosRadicacionTareaWorkflowAsync(
            IReadOnlyCollection<RelacionCamposRutaWorklflowModel>? relaciones);
    }

    /// <summary>
    /// Ejecuta validaciones seguras y totalmente en memoria antes de construir o registrar una tarea de workflow.
    /// </summary>
    public sealed class ValidaDatosRadicacionTareaWorkflowService : IValidaDatosRadicacionTareaWorkflowService
    {
        private static readonly Regex DigitsRegex = new(@"\d+", RegexOptions.Compiled);

        /// <inheritdoc />
        public Task<AppResponses<List<ValidationError>?>> ValidaDatosRadicacionTareaWorkflowAsync(
            IReadOnlyCollection<RelacionCamposRutaWorklflowModel>? relaciones)
        {
            try
            {
                if (relaciones == null)
                {
                    return Task.FromResult(ValidationFail(
                    [
                        ValidationHelper.CreateError("relacionCamposRutaWorklflow", "Lista requerida", "Required", null)
                    ]));
                }

                if (relaciones.Count == 0)
                {
                    return Task.FromResult(new AppResponses<List<ValidationError>?>
                    {
                        success = true,
                        message = "Sin resultados",
                        errors = [],
                        data = []
                    });
                }

                var errores = new List<ValidationError>();

                foreach (var relacion in relaciones)
                {
                    if (relacion == null)
                    {
                        errores.Add(ValidationHelper.CreateError(
                            "RelacionCamposRutaWorklflow",
                            "Relacion requerida",
                            "Required",
                            null));
                        continue;
                    }

                    var fieldName = string.IsNullOrWhiteSpace(relacion.NombreCampoPlantilla)
                        ? relacion.NombreCampoRuta?.Trim() ?? "Campo"
                        : relacion.NombreCampoPlantilla.Trim();

                    var aliasCampo = AliasCamposRadicacionEntrante.ResolverAlias(fieldName);
                    var valor = relacion.DatoCampoPlantilla;

                    if (EsCampoRequerido(relacion) && string.IsNullOrWhiteSpace(valor))
                    {
                        errores.Add(ValidationHelper.CreateError(
                            fieldName,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "Required"),
                            "Required",
                            valor));
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(valor))
                    {
                        continue;
                    }

                    var maxLength = ResolveMaxLength(relacion.DimensionCampoPlantilla, relacion.DimensionCampoRuta);
                    if (maxLength > 0 && valor.Length > maxLength)
                    {
                        errores.Add(ValidationHelper.CreateError(
                            fieldName,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "MaxLength"),
                            "MaxLength",
                            valor));
                    }

                    var tipos = ResolveTipos(relacion.TipoCampoPlantilla, relacion.TipoCampoRuta);
                    if (tipos.Count > 0 && tipos.Any(tipo => !EsCompatibleConTipo(valor, tipo)))
                    {
                        errores.Add(ValidationHelper.CreateError(
                            fieldName,
                            AliasCamposRadicacionEntrante.ConstruirMensajeValidacion(aliasCampo, "InvalidType"),
                            "InvalidType",
                            valor));
                    }
                }

                if (errores.Count > 0)
                {
                    return Task.FromResult(ValidationFail(errores));
                }

                return Task.FromResult(new AppResponses<List<ValidationError>?>
                {
                    success = true,
                    message = "Validación exitosa",
                    errors = [],
                    data = []
                });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AppResponses<List<ValidationError>?>
                {
                    success = false,
                    message = "Error validando datos de radicacion para tarea workflow",
                    errors =
                    [
                        new AppError
                        {
                            Field = "ValidaDatosRadicacionTareaWorkflowAsync",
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

        private static bool EsCampoRequerido(RelacionCamposRutaWorklflowModel relacion)
        {
            var metadata = string.Join(" ",
                relacion.TipoCampoPlantilla ?? string.Empty,
                relacion.DimensionCampoPlantilla ?? string.Empty,
                relacion.TipoCampoRuta ?? string.Empty,
                relacion.DimensionCampoRuta ?? string.Empty);

            return metadata.Contains("required", StringComparison.OrdinalIgnoreCase)
                || metadata.Contains("not null", StringComparison.OrdinalIgnoreCase)
                || metadata.Contains("notnull", StringComparison.OrdinalIgnoreCase)
                || metadata.Contains("obligatorio", StringComparison.OrdinalIgnoreCase)
                || metadata.Contains("requerido", StringComparison.OrdinalIgnoreCase);
        }

        private static int ResolveMaxLength(params string[] dimensions)
        {
            var candidates = new List<int>();

            foreach (var dimension in dimensions)
            {
                if (string.IsNullOrWhiteSpace(dimension))
                {
                    continue;
                }

                var match = DigitsRegex.Match(dimension);
                if (match.Success && int.TryParse(match.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var length) && length > 0)
                {
                    candidates.Add(length);
                }
            }

            return candidates.Count == 0 ? 0 : candidates.Min();
        }

        private static List<string> ResolveTipos(params string[] rawTypes)
        {
            return rawTypes
                .Where(tipo => !string.IsNullOrWhiteSpace(tipo))
                .SelectMany(tipo => tipo
                    .Split(['|', ',', ';', '/'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Where(tipo => !EsMarcadorDeRegla(tipo))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static bool EsMarcadorDeRegla(string value)
        {
            return value.Equals("required", StringComparison.OrdinalIgnoreCase)
                || value.Equals("not null", StringComparison.OrdinalIgnoreCase)
                || value.Equals("notnull", StringComparison.OrdinalIgnoreCase)
                || value.Equals("obligatorio", StringComparison.OrdinalIgnoreCase)
                || value.Equals("requerido", StringComparison.OrdinalIgnoreCase);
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
                case "numericid":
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

                case "guid":
                case "uuid":
                case "uniqueidentifier":
                    return Guid.TryParse(valor, out _);

                case "email":
                case "correo":
                case "correo electronico":
                case "correo electrónico":
                    return valor.Contains('@')
                        && valor.Contains('.')
                        && !valor.Contains(' ');

                case "char":
                case "varchar":
                case "nvarchar":
                case "tinytext":
                case "text":
                case "mediumtext":
                case "longtext":
                case "string":
                case "enum":
                case "set":
                case "json":
                    return true;
            }

            return true;
        }
    }
}
