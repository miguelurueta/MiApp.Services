
using System;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Claims
{
    /// <summary>
    /// 🔐 Catálogo ÚNICO de claims WF
    /// Fuente de verdad para builders y metadata WF
    /// </summary>
    public static class DocuArchiWFClaims
    {
        public const string CambiarTipologiaDocumental = "wf.documentos.cambiar-tipologia";

        // =========================
        // SELECCIÓN / IMAGEN / INTERACCIÓN
        // =========================
        public const string SeleccionManual = "wf.seleccion.manual";
        public const string SeleccionAutomatico = "wf.seleccion.automatico";
        public const string ImagenActualizar = "wf.imagen.actualizar";
        public const string DatosExternos = "wf.datos.externos";
        public const string InteractuarApps = "wf.interactuar.apps";
        public const string InteractuarMensajeria = "wf.interactuar.mensajeria";
        public const string InteractuarAlertas = "wf.interactuar.alertas";
        public const string ImagenIndiceEditar = "wf.imagen.indice.editar";
        public const string RutaCambiar = "wf.ruta.cambiar";
        public const string AnotacionesInteractuar = "wf.anotaciones.interactuar";
        public const string PendienteInteractuar = "wf.pendiente.interactuar";

        // =========================
        // FIRMA / STAMP
        // =========================
        public const string FirmaAgregar = "wf.firma.agregar";
        public const string StampAgregar = "wf.stamp.agregar";
        public const string FirmaDigital = "wf.firma.digital";

        // =========================
        // IMÁGENES / SELLOS
        // =========================
        public const string ImagenAdjuntarUsuario = "wf.imagen.adjuntar.usuario";
        public const string ImagenImprimir = "wf.imagen.imprimir";
        public const string CodigoDefaultEjecutar = "wf.codigo.default.ejecutar";
        public const string ImagenAdjuntarPredeterminada = "wf.imagen.adjuntar.predeterminada";
        public const string SelloAdjuntar = "wf.sello.adjuntar";

        // =========================
        // USUARIO / TAREAS
        // =========================
        public const string UsuarioCambiar = "wf.usuario.cambiar";
        public const string TareaRecuperar = "wf.tarea.recuperar";
        public const string TareaUnir = "wf.tarea.unir";
        public const string TareaReasignar = "wf.tarea.reasignar";
        public const string TareaDevolver = "wf.tarea.devolver";
        public const string TareaWorkflowReasignar = "wf.tarea.workflow.reasignar";
        public const string TareaWorkflowReasignarSii = "wf.tarea.workflow.reasignar.sii";
        public const string TareaAsignar = "wf.tarea.asignar";

        // =========================
        // DOCUMENTOS / ÍNDICES
        // =========================
        public const string DocumentoDuplicar = "wf.documento.duplicar";
        public const string DocumentoAgregarLibre = "wf.documento.agregar.libre";
        public const string DocumentoAgregarTrd = "wf.documento.agregar.trd";
        public const string IndiceEditar = "wf.indice.editar";
        public const string DocumentoCopiaExpediente = "wf.doc.copia.expediente";
        public const string IndiceBatchActualizar = "wf.indice.batch.actualizar";

        // OJO: existe en tu archivo de permisos (aunque no estaba en tu listado UNKNOWN)    UTIL_VISOR_EXPRESS
        public const string UTIL_SAVE_DOCUMENT = "wf.documento.guardar";

        // =========================
        // ACTIVIDADES / RESPUESTAS / COMPARTIR
        // =========================
        public const string ActividadSeleccionarArea = "wf.actividad.seleccionar.area";
        public const string ActividadSeleccionarUsuario = "wf.actividad.seleccionar.usuario";

        public const string RespuestaLibre = "wf.respuesta.libre";
        public const string RespuestaTramite = "wf.respuesta.tramite";
        public const string RespuestaTramiteReasignar = "wf.respuesta.tramite.reasignar";

        public const string CompartirUsuarioInterno = "wf.compartir.usuario.interno";
        public const string CompartirEmail = "wf.compartir.email";

        // =========================
        // ESTADOS / LISTAS
        // =========================
        public const string EstadoPendienteAprobacion = "wf.estado.pendiente.aprobacion";
        public const string ListaPendienteAprobacion = "wf.lista.pendiente.aprobacion";

        // =========================
        // FLUJOS / GESTIÓN (están en tu archivo de permisos) RespuestaReversar   REVERSA_RESPUESTA
        // =========================
        public const string FlujoCambiar = "wf.flujo.cambiar";
        public const string GESTION_FLUJOS_TRABAJO = "wf.flujo.gestionar";
        public const string REVERSA_RESPUESTA = "wf.respuesta.reversar";

        // =========================
        // UTILIDADES
        // =========================
        public const string UtilPaginacion = "wf.util.paginacion";
        public const string UtilCopiaEstructuraProduccion = "wf.util.copia.estructura.produccion";
        public const string UtilRelacionaExpediente = "wf.util.relaciona.expediente";
        public const string UTIL_ITER_PENDIENTE = "wf.util.iter.pendiente";

        // =========================
        // GABINETE
        // =========================
        public const string GabineteExportar = "wf.gabinete.exportar";
        public const string GabineteMasterEliminar = "wf.gabinete.master.eliminar";

        // =========================
        // VISOR / REASIGNACIÓN
        // =========================
        public const string VisorExpress = "wf.visor.express";
        public const string ReasignUserGestionar = "wf.reasign.user.gestionar";

        // =========================
        // VERSIONAMIENTO
        // =========================
        public const string VerVersionRestaurar = "wf.ver.version.restaurar";
        public const string VerVersionEliminar = "wf.ver.version.eliminar";
        public const string VerVersionReemplazar = "wf.ver.version.reemplazar";
        public const string VerMasterVersionReemplazar = "wf.ver.master.version.reemplazar";

        // =========================
        // SII
        // =========================
        public const string SiiRegistroTareaRuta = "wf.sii.tarea.registro.ruta";
        public const string SiiRegistroTareaFlujo = "wf.sii.tarea.registro.flujo";
        public const string SiiGestionTareaRue = "wf.sii.tarea.gestion.rue";
        public const string SiiGestionTareaVirtual = "wf.sii.tarea.gestion.virtual";
        public const string SII_GETION_TAREA = "wf.sii.tarea.gestion";

        // =========================
        // CONSULTAS (está en tu archivo de permisos)
        // =========================
        public const string CONSULTA_FLUJOS_TAREA = "wf.tarea.flujos.consultar";
        public const string SII_MODULO_MIGRACION = "wf.sii.modulo.migracion";
    }
}
