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

                var camposEntrada = ToFieldMap(request);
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

        private static Dictionary<string, object?> ToFieldMap(RegistrarRadicacionEntranteRequestDto request)
        {
            var map = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            foreach (var campo in request.Campos ?? [])
            {
                if (campo == null || string.IsNullOrWhiteSpace(campo.NombreCampo))
                {
                    continue;
                }

                map[campo.NombreCampo.Trim()] = campo.Valor?.Trim();
            }

            map["Destinatario_Externo_id_Dest_Ext"] = request.Remitente?.id_Dest_Ext > 0 ? request.Remitente.id_Dest_Ext.ToString() : map.GetValueOrDefault("Destinatario_Externo_id_Dest_Ext");
            map["Remit_Dest_Interno_id_Remit_Dest_Int"] = request.Destinatario?.id_Remit_Dest_Int > 0 ? request.Destinatario.id_Remit_Dest_Int.ToString() : map.GetValueOrDefault("Remit_Dest_Interno_id_Remit_Dest_Int");
            map["System_Plantilla_Radicado_id_Plantilla"] = request.IdPlantilla > 0 ? request.IdPlantilla.ToString() : map.GetValueOrDefault("System_Plantilla_Radicado_id_Plantilla");
            map["Numero_Folios"] = request.numeroFolios?.ToString() ?? map.GetValueOrDefault("Numero_Folios");
            map["Destinatario_Cor"] = !string.IsNullOrWhiteSpace(request.Destinatario?.Destinatario) ? request.Destinatario.Destinatario : map.GetValueOrDefault("Destinatario_Cor");
            map["Remitente_Cor"] = !string.IsNullOrWhiteSpace(request.Remitente?.Nombre) ? request.Remitente.Nombre : map.GetValueOrDefault("Remitente_Cor");
            map["Anexos_Cor"] = !string.IsNullOrWhiteSpace(request.ANEXOS_COR) ? request.ANEXOS_COR : map.GetValueOrDefault("Anexos_Cor");
            map["Asunto"] = !string.IsNullOrWhiteSpace(request.ASUNTO) ? request.ASUNTO : map.GetValueOrDefault("Asunto");
            var descripcionTramite = request.Tipo_tramite?.Descripcion?.Trim();
            map["Descripcion_Documento"] = !string.IsNullOrWhiteSpace(descripcionTramite)
                ? descripcionTramite
                : map.GetValueOrDefault("Descripcion_Documento");
            map["Descripcion"] = !string.IsNullOrWhiteSpace(descripcionTramite)
                ? descripcionTramite
                : map.GetValueOrDefault("Descripcion");
            map["FECHALIMITERESPUESTA"] = !string.IsNullOrWhiteSpace(request.FECHALIMITERESPUESTA) ? request.FECHALIMITERESPUESTA : map.GetValueOrDefault("FECHALIMITERESPUESTA");
            map["Tipo_radicado_plantilla"] = request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado > 0 ? request.TipoPlantillaRadicado.IdTipoPlantillaRdicado.ToString() : map.GetValueOrDefault("Tipo_radicado_plantilla");
            map["TipoRadicado"] = !string.IsNullOrWhiteSpace(request.TipoRadicado?.TipoRadicacion) ? request.TipoRadicado.TipoRadicacion : map.GetValueOrDefault("TipoRadicado");
            map["IdtipoRadicado"] = request.TipoRadicado?.IdTipoRadicado > 0 ? request.TipoRadicado.IdTipoRadicado.ToString() : map.GetValueOrDefault("IdtipoRadicado");
            map["IdTipoRadicado"] = request.TipoRadicado?.IdTipoRadicado > 0 ? request.TipoRadicado.IdTipoRadicado.ToString() : map.GetValueOrDefault("IdTipoRadicado");

            return map;
        }
    }
}
