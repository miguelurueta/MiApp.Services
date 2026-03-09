namespace MiApp.Services.Service.Radicacion.Tramite
{
    /// <summary>
    /// Catalogo centralizado de campos fijos de radicacion entrante.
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
}
