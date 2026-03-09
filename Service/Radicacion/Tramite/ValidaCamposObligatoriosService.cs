using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.ErrorController;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    /// <summary>
    /// Catálogo centralizado de campos fijos de radicación entrante.
    /// </summary>
    public static class CamposFijosRadicacionEntrante
    {
        public static readonly IReadOnlyCollection<string> Todos =
        [
            "Destinatario_Externo_id_Dest_Ext",
            "Remit_Dest_Interno_id_Remit_Dest_Int",
            "Usuario_Radicador_id_usuario",
            "System_Plantilla_Radicado_id_Plantilla",
            "Consecutivo_Rad",
            "Consecutivo_CodBarra",
            "Fecha_Radicado",
            "Fecha_Documento",
            "Descripcion_Documento",
            "Numero_Folios",
            "Flag_Flow",
            "Estado_Radicado",
            "Destinatario_Cor",
            "Remitente_Cor",
            "Anexos_Cor",
            "Asunto",
            "Expediente",
            "id_Expediente",
            "Codigo_Sede",
            "CITARADICADO",
            "FECHALIMITERESPUESTA",
            "Id_Imagen",
            "Nombre_Gabinete",
            "Id_area_remit_dest_interno",
            "Area_remit_dest_interno",
            "CARGO_DESTINATARIO",
            "Tipo_radicado_plantilla",
            "Estado_Leido",
            "tipo_doc_entrante_id_tipo_doc_entrante",
            "id_tipo_flujo_workflow",
            "TipoRadicado",
            "IdtipoRadicado",
            "IdTipoRadicado"
        ];

        public static readonly IReadOnlyCollection<string> Requeridos =
        [
            "Destinatario_Externo_id_Dest_Ext",
            "Remit_Dest_Interno_id_Remit_Dest_Int",
            "Usuario_Radicador_id_usuario",
            "System_Plantilla_Radicado_id_Plantilla",
            "Consecutivo_Rad",
            "Consecutivo_CodBarra",
            "Fecha_Radicado",
            "Descripcion_Documento",
            "Numero_Folios",
            "Destinatario_Cor",
            "Remitente_Cor",
            "Anexos_Cor",
            "Asunto",
            "Codigo_Sede",
            "FECHALIMITERESPUESTA",
            "Id_area_remit_dest_interno",
            "Area_remit_dest_interno",
            "CARGO_DESTINATARIO",
            "Tipo_radicado_plantilla",
            "TipoRadicado",
            "IdtipoRadicado",
            "IdTipoRadicado"
        ];
    }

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

                var camposEntrada = ToFieldMap(request);

                foreach (var campo in CamposFijosRadicacionEntrante.Requeridos)
                {
                    if (!camposEntrada.TryGetValue(campo, out var value) || IsEmpty(value))
                    {
                        errores.Add(ValidationHelper.CreateError(campo, "Campo fijo obligatorio", "Required", value));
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
                        errores.Add(ValidationHelper.CreateError(campoDinamico, "Campo dinámico obligatorio", "Required", value));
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

            map["Destinatario_Externo_id_Dest_Ext"] = request.Remitente?.id_Dest_Ext > 0 ? request.Remitente.id_Dest_Ext : map.GetValueOrDefault("Destinatario_Externo_id_Dest_Ext");
            map["Remit_Dest_Interno_id_Remit_Dest_Int"] = request.Destinatario?.id_Remit_Dest_Int > 0 ? request.Destinatario.id_Remit_Dest_Int : map.GetValueOrDefault("Remit_Dest_Interno_id_Remit_Dest_Int");
            map["System_Plantilla_Radicado_id_Plantilla"] = request.IdPlantilla > 0 ? request.IdPlantilla : map.GetValueOrDefault("System_Plantilla_Radicado_id_Plantilla");
            map["Numero_Folios"] = request.numeroFolios ?? map.GetValueOrDefault("Numero_Folios");
            map["Destinatario_Cor"] = !string.IsNullOrWhiteSpace(request.Destinatario?.Destinatario) ? request.Destinatario.Destinatario : map.GetValueOrDefault("Destinatario_Cor");
            map["Remitente_Cor"] = !string.IsNullOrWhiteSpace(request.Remitente?.Nombre) ? request.Remitente.Nombre : map.GetValueOrDefault("Remitente_Cor");
            map["Anexos_Cor"] = !string.IsNullOrWhiteSpace(request.ANEXOS_COR) ? request.ANEXOS_COR : map.GetValueOrDefault("Anexos_Cor");
            map["Asunto"] = !string.IsNullOrWhiteSpace(request.ASUNTO) ? request.ASUNTO : map.GetValueOrDefault("Asunto");
            map["FECHALIMITERESPUESTA"] = !string.IsNullOrWhiteSpace(request.FECHALIMITERESPUESTA) ? request.FECHALIMITERESPUESTA : map.GetValueOrDefault("FECHALIMITERESPUESTA");
            map["Tipo_radicado_plantilla"] = request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado > 0 ? request.TipoPlantillaRadicado.IdTipoPlantillaRdicado : map.GetValueOrDefault("Tipo_radicado_plantilla");
            map["TipoRadicado"] = !string.IsNullOrWhiteSpace(request.TipoRadicado?.TipoRadicacion) ? request.TipoRadicado.TipoRadicacion : map.GetValueOrDefault("TipoRadicado");
            map["IdtipoRadicado"] = request.TipoRadicado?.IdTipoRadicado > 0 ? request.TipoRadicado.IdTipoRadicado : map.GetValueOrDefault("IdtipoRadicado");
            map["IdTipoRadicado"] = request.TipoRadicado?.IdTipoRadicado > 0 ? request.TipoRadicado.IdTipoRadicado : map.GetValueOrDefault("IdTipoRadicado");

            return map;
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
