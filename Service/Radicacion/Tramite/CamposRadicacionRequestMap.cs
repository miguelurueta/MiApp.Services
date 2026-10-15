using MiApp.DTOs.DTOs.Radicacion.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    internal static class CamposRadicacionRequestMap
    {
        public static Dictionary<string, object?> Build(RegistrarRadicacionEntranteRequestDto request)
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

            // Preserve the physical legacy contract used by production templates.
            SetIfHasValue(map, "Destinatario_Externo_id_Dest_Ext", request.Destinatario?.id_Remit_Dest_Int);
            SetIfHasValue(map, "Remit_Dest_Interno_id_Remit_Dest_Int", request.Remitente?.id_Dest_Ext);
            SetIfHasValue(map, "System_Plantilla_Radicado_id_Plantilla", request.IdPlantilla);
            SetIfHasValue(map, "Numero_Folios", request.numeroFolios);
            SetIfHasText(map, "Destinatario_Cor", request.Destinatario?.Destinatario);
            SetIfHasText(map, "Remitente_Cor", ResolveRemitenteNombre(request.Remitente?.Nombre));
            SetIfHasText(map, "ANEXOS_COR", request.ANEXOS_COR);
            SetIfHasText(map, "Anexos_Cor", request.ANEXOS_COR);
            SetIfHasText(map, "ASUNTO", request.ASUNTO);
            SetIfHasText(map, "Asunto", request.ASUNTO);

            var descripcionTramite = request.Tipo_tramite?.Descripcion?.Trim();
            SetIfHasText(map, "Descripcion_Documento", descripcionTramite);
            SetIfHasText(map, "Descripcion", descripcionTramite);
            SetIfHasText(map, "FECHALIMITERESPUESTA", request.FECHALIMITERESPUESTA);
            SetIfHasValue(map, "Tipo_radicado_plantilla", request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado);
            SetIfHasValue(map, "IdTipoPlantillaRdicado", request.TipoPlantillaRadicado?.IdTipoPlantillaRdicado);
            SetIfHasText(map, "TipoPlantillaRadicado", request.TipoPlantillaRadicado?.TipoPlantillaRadicado);
            SetIfHasText(map, "TipoRadicado", request.TipoRadicado?.TipoRadicacion);
            SetIfHasValue(map, "IdtipoRadicado", request.TipoRadicado?.IdTipoRadicado);
            SetIfHasValue(map, "IdTipoRadicado", request.TipoRadicado?.IdTipoRadicado);
            SetIfHasValue(map, "id_tipo_flujo_workflow", request.RE_flujo_trabajo?.id_tipo_flujo_workflow);
            SetIfHasText(map, "NombreFlujo", request.RE_flujo_trabajo?.NombreFlujo);
            SetIfHasValue(map, "tipo_doc_entrante_id_tipo_doc_entrante", request.Tipo_tramite?.tipo_doc_entrante);
            SetIfHasValue(map, "tipo_doc_entrante", request.Tipo_tramite?.tipo_doc_entrante);
            SetIfHasText(map, "Expediente", request.expedienteRelacionado?.Expediente);
            SetIfHasValue(map, "id_Expediente", request.expedienteRelacionado?.idExpediente);

            return map;
        }

        private static void SetIfHasText(IDictionary<string, object?> map, string key, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                map[key] = value.Trim();
            }
        }

        private static void SetIfHasValue(IDictionary<string, object?> map, string key, int? value)
        {
            if (value.HasValue && value.Value > 0)
            {
                map[key] = value.Value;
            }
        }

        private static string ResolveRemitenteNombre(string? value)
        {
            var raw = value?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var separatorIndex = raw.IndexOf('|');
            return separatorIndex < 0
                ? raw
                : raw[..separatorIndex].Trim();
        }
    }
}
