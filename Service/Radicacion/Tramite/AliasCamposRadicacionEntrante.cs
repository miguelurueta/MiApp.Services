using MiApp.Models.Models.Radicacion.PlantillaRadicado;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    /// <summary>
    /// Resuelve alias descriptivos para mensajes de validación de radicación entrante.
    /// </summary>
    public static class AliasCamposRadicacionEntrante
    {
        private static readonly IReadOnlyDictionary<string, string> AliasCamposFijos =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["TipoRadicado"] = "Tipo de Radicado",
                ["IdtipoRadicado"] = "Tipo de Radicado",
                ["IdTipoRadicado"] = "Tipo de Radicado",
                ["Anexos_Cor"] = "Anexos del Radicado",
                ["FECHALIMITERESPUESTA"] = "Fecha Límite Respuesta",
                ["Asunto"] = "Asunto",
                ["id_tipo_flujo_workflow"] = "Flujo trámite",
                ["Remitente_Cor"] = "Solicitante",
                ["Remit_Dest_Interno_id_Remit_Dest_Int"] = "Solicitante",
                ["Destinatario_Cor"] = "Responsable del trámite",
                ["Destinatario_Externo_id_Dest_Ext"] = "Responsable del trámite",
                ["Numero_Folios"] = "Número Folios"
            };

        /// <summary>
        /// Obtiene el alias para un campo fijo o dinámico de plantilla.
        /// </summary>
        /// <param name="nombreCampo">Nombre técnico del campo.</param>
        /// <param name="detallePlantilla">Detalle dinámico de plantilla para resolver Alias_Campo.</param>
        /// <returns>Alias descriptivo si existe; de lo contrario el nombre técnico.</returns>
        public static string ResolverAlias(
            string nombreCampo,
            IReadOnlyCollection<DetallePlantillaRadicado>? detallePlantilla = null)
        {
            if (string.IsNullOrWhiteSpace(nombreCampo))
            {
                return string.Empty;
            }

            if (AliasCamposFijos.TryGetValue(nombreCampo, out var aliasFijo))
            {
                return aliasFijo;
            }

            var detalle = (detallePlantilla ?? [])
                .FirstOrDefault(x => x != null
                    && !string.IsNullOrWhiteSpace(x.Campo_Plantilla)
                    && string.Equals(x.Campo_Plantilla.Trim(), nombreCampo.Trim(), StringComparison.OrdinalIgnoreCase));

            if (!string.IsNullOrWhiteSpace(detalle?.Alias_Campo))
            {
                return detalle.Alias_Campo.Trim();
            }

            return nombreCampo;
        }

        /// <summary>
        /// Construye mensaje funcional de validación para frontend según tipo de validación.
        /// </summary>
        /// <param name="aliasCampo">Alias descriptivo del campo.</param>
        /// <param name="tipoValidacion">Tipo de validación (Required, Unique, InvalidType, MaxLength).</param>
        /// <returns>Mensaje funcional estandarizado.</returns>
        public static string ConstruirMensajeValidacion(string aliasCampo, string tipoValidacion)
        {
            if (string.IsNullOrWhiteSpace(aliasCampo))
            {
                aliasCampo = "Campo";
            }

            var prefijo = $"Campo {aliasCampo}:";
            return tipoValidacion?.Trim() switch
            {
                "Required" => $"{prefijo} requerido.",
                "Unique" => $"{prefijo} valor existente.",
                "InvalidType" => $"{prefijo} formato no compatible.",
                "MaxLength" => $"{prefijo} supera la longitud máxima permitida.",
                _ => $"{prefijo} mensaje de validación."
            };
        }
    }
}
