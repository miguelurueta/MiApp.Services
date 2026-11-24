namespace MiApp.Services.Service.Seguridad.Autorizacion.Claims
{
    /// <summary>
    /// 📬 Catálogo único de claims RA (Radicación / Correspondencia)
    /// Fuente de verdad para builders y metadata
    /// </summary>
    public static class DocuArchiRAClaims
    {
        public const string CambiarTipologiaDocumental = "ra.documentos.cambiar-tipologia";

        // ---- Consultas ----
        public const string Consultar = "ra.consultar";

        // ---- Control ----
        public const string ControlArchivar = "ra.control.archivar";
        public const string ControlCorrespondencia = "ra.control.correspondencia";
        public const string ControlReasignar = "ra.control.reasignar";
        public const string ControlReversar = "ra.control.reversar";

        // ---- Correspondencia ----
        public const string GestionSimple = "ra.correspondencia.gestion.simple";
        public const string Historial = "ra.correspondencia.historial";
        public const string Reasignar = "ra.correspondencia.reasignar";
        public const string RemisionInterna = "ra.correspondencia.remision.interna";

        // ---- Destino interno ----
        public const string DestinoInternoAdicionar = "ra.destino.interno.adicionar";

        // ---- Gestión ----
        public const string GestionCorrespondencia = "ra.gestion.correspondencia";
        public const string GestionReportes = "ra.gestion.reportes";
        public const string GestionRespuesta = "ra.gestion.respuesta";

        // ---- Guías ----
        public const string GuiaEditar = "ra.guia.editar";
        public const string GuiaEliminar = "ra.guia.eliminar";

        // ---- Radicación interna ----
        public const string InternaConsultar = "ra.interna.consultar";
        public const string InternaDocumentoEditar = "ra.interna.documento.editar";
        public const string InternaNombreTercero = "ra.interna.nombre.tercero";
        public const string InternaRadicacion = "ra.interna.radicacion";
        public const string InternaRadicadoEditar = "ra.interna.radicado.editar";

        // ---- Terceros ----
        public const string TerceroAdicionar = "ra.interna.tercero.adicionar";
        public const string TerceroEditar = "ra.interna.tercero.editar";
        public const string TerceroEliminar = "ra.interna.tercero.eliminar";

        // ---- Tipos de trámite ----
        public const string TipoTramiteEditar = "ra.interna.tipo.tramite.editar";

        // ---- Radicado ----
        public const string RadicadoImprimir = "ra.radicado.imprimir";

        public const string CorrespondenciaArchivar = "ra.correspondencia.archivar";
        public const string CorrespondenciaReversar = "ra.correspondencia.reversar";

        public const string GuiaGenerar = "ra.guia.generar";
        public const string GuiaImprimir = "ra.guia.imprimir";

        public const string RadicadoCrear = "ra.radicado.crear";
        public const string RadicadoEditar = "ra.radicado.editar";
        public const string RadicadoEliminar = "ra.radicado.eliminar";
        public const string ConsultaPreviaAnexarExpediente = "ra.consulta-previa.anexar-expediente";
        public const string ConsultaPreviaRelacionarRadicado = "ra.consulta-previa.relacionar-radicado";
    }
}
