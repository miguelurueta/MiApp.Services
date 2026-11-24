using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System.Collections.Generic;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WF
{
    /// <summary>
    /// 📌 Metadata WF alineado al catálogo de claims (wf.*)
    /// Fuente: DocuArchiPermissionsWF / DocuArchiWFClaims
    /// </summary>
    public static class WorkflowPermissionMetadata
    {
        private const string Table = "permisos_usuario_workflow";

        /// <summary>Enumera metadatos de permisos WORKFLOW e identifica el campo persistido de cambio de tipología.</summary>
        /// <returns>Catálogo compatible con los consumidores de metadatos del módulo.</returns>
        public static IEnumerable<PermissionMetadata> All()
        {
            yield return P("wf.documentos.cambiar-tipologia", "UTIL_WF_UPDATE_TIPOLOGIA", "Cambiar tipología documental");

            // =========================
            // SELECCIÓN / IMAGEN / INTERACCIÓN
            // =========================
            yield return P("wf.seleccion.manual", "SELECCION_MANUAL", "Selección manual");
            yield return P("wf.seleccion.automatico", "SELECCION_AUTOMATICO", "Selección automática");
            yield return P("wf.imagen.actualizar", "ACTUALIZAR_IMAGEN", "Actualizar imagen");
            yield return P("wf.datos.externos", "DATOS_EXTERNOS", "Datos externos");
            yield return P("wf.interactuar.apps", "INTERACTUAR_APLICACIONES", "Interactuar aplicaciones");
            yield return P("wf.interactuar.mensajeria", "INTERACTUAR_MENSAJERIA", "Interactuar mensajería");
            yield return P("wf.interactuar.alertas", "INTERACTUAR_ALERTAS", "Interactuar alertas");
            yield return P("wf.imagen.indice.editar", "EDITAR_INDICE_IMAGEN", "Editar índice imagen");
            yield return P("wf.ruta.cambiar", "CAMBIO_RUTA", "Cambio de ruta");
            yield return P("wf.anotaciones.interactuar", "INTERACTUAR_ANOTACIONES", "Interactuar anotaciones");
            yield return P("wf.pendiente.interactuar", "INTERACTUAR_PENDIENTE", "Interactuar pendiente");

            // =========================
            // FIRMA / STAMP
            // =========================
            yield return P("wf.firma.agregar", "AGREGAR_FIRMA", "Agregar firma");
            yield return P("wf.stamp.agregar", "AGREGAR_STAMP", "Agregar stamp");
            yield return P("wf.firma.digital", "FIRMA_DIGITAL_DOCUMENTO_WF", "Firma digital WF");

            // =========================
            // IMÁGENES / SELLOS
            // =========================
            yield return P("wf.imagen.adjuntar.usuario", "ADJUNTAR_IMAGENES_USUARIO", "Adjuntar imágenes usuario");
            yield return P("wf.imagen.imprimir", "IMPRIMIR_IMAGENES", "Imprimir imágenes");
            yield return P("wf.codigo.default.ejecutar", "EJECUTAR_CODIGO_DEFAULT", "Ejecutar código default");
            yield return P("wf.imagen.adjuntar.predeterminada", "ADJUNTAR_IMAGENES_PREDETERMINADA", "Adjuntar imágenes predeterminadas");
            yield return P("wf.sello.adjuntar", "ADJUNTAR_SELLO", "Adjuntar sello");

            // =========================
            // USUARIO / TAREAS
            // =========================
            yield return P("wf.usuario.cambiar", "CAMBIO_USUARIO", "Cambio de usuario");
            yield return P("wf.tarea.recuperar", "RECUPERAR_TAREA", "Recuperar tarea");
            yield return P("wf.tarea.unir", "UNIR_TAREA", "Unir tarea");
            yield return P("wf.tarea.reasignar", "REASIGNA_TAREA", "Reasignar tarea");
            yield return P("wf.tarea.devolver", "DEVOLVER_TAREA", "Devolver tarea");

            yield return P("wf.tarea.workflow.reasignar", "REASIGNA_TAREA_WORKFLOW", "Reasignar tarea workflow");
            yield return P("wf.tarea.workflow.reasignar.sii", "REASIGNA_TAREA_WORKFLOW_SII", "Reasignar tarea workflow SII");

            yield return P("wf.tarea.asignar", "UTIL_ASIGNA_TAREA", "Asignar tarea");

            // =========================
            // DOCUMENTOS / ÍNDICES
            // =========================
            yield return P("wf.documento.duplicar", "DUPLICAR_DOCUMENTO", "Duplicar documento");
            yield return P("wf.documento.agregar.libre", "AGREGAR_DOCUMENTO_LIBRE", "Agregar documento libre");
            yield return P("wf.documento.agregar.trd", "AGREGAR_DOCUMENTO_TRD", "Agregar documento TRD");
            yield return P("wf.indice.editar", "EDITAR_INDICE_WORKFLOW", "Editar índice workflow");

            yield return P("wf.doc.copia.expediente", "COPIA_DOCUMENTO_EXPEDIENTE", "Copia documento expediente");
            yield return P("wf.indice.batch.actualizar", "ACTUALIZA_INDICE_BATCH", "Actualiza índice batch");

            // OJO: está en DocuArchiPermissionsWF (si no existe en BD, QA te lo marcará como EXTRA en metadata)
            yield return P("wf.documento.guardar", "UTIL_SAVE_DOCUMENT", "Guardar documento");

            // =========================
            // ACTIVIDADES
            // =========================
            yield return P("wf.actividad.seleccionar.area", "SELECCIONA_ACTIVIDAD_AREA", "Seleccionar actividad por área");
            yield return P("wf.actividad.seleccionar.usuario", "SELECCIONA_ACTIVIDAD_USUARIO", "Seleccionar actividad por usuario");

            // =========================
            // RESPUESTAS / COMPARTIR
            // =========================
            yield return P("wf.respuesta.libre", "RESPUESTA_LIBRE", "Respuesta libre");
            yield return P("wf.compartir.usuario.interno", "COMPARTE_USUARIO_INTERNO", "Compartir con usuario interno");
            yield return P("wf.compartir.email", "COMPARTE_CORREO", "Compartir por correo");

            yield return P("wf.respuesta.tramite", "RESPUESTA_TRAMITE", "Respuesta trámite");
            yield return P("wf.respuesta.tramite.reasignar", "REASIGNA_RESPUESTA_TRAMITE", "Reasignar respuesta trámite");

            // =========================
            // ESTADOS / LISTAS
            // =========================
            yield return P("wf.estado.pendiente.aprobacion", "ESTADO_PENDIENTE_APROBACION", "Estado pendiente aprobación");
            yield return P("wf.lista.pendiente.aprobacion", "LISTA_ESTADO_PENDIENTE_APROBACION", "Lista pendiente aprobación");

            // =========================
            // FLUJOS / GESTIÓN (existen en tu catálogo)
            // =========================
            yield return P("wf.flujo.cambiar", "CAMBIA_FLUJO_TRABAJO", "Cambiar flujo de trabajo");
            yield return P("wf.flujo.gestionar", "GESTION_FLUJOS_TRABAJO", "Gestionar flujos de trabajo");
            yield return P("wf.respuesta.reversar", "REVERSA_RESPUESTA", "Reversar respuesta");

            // =========================
            // UTILIDADES
            // =========================
            yield return P("wf.util.paginacion", "UTIL_PAGINACION", "Paginación");
            yield return P("wf.util.copia.estructura.produccion", "COPIA_ESTRUCTURA_PRODUCCION", "Copia estructura producción");
            yield return P("wf.util.relaciona.expediente", "RELACIONA_EXPEDIENTE", "Relaciona expediente");
            yield return P("wf.util.iter.pendiente", "UTIL_ITER_PENDIENTE", "Iterar pendiente");

            // =========================
            // GABINETE
            // =========================
            yield return P("wf.gabinete.exportar", "EXPORTA_GABINETE", "Exportar gabinete");
            yield return P("wf.gabinete.master.eliminar", "MASTER_ELIMINA_GABINETE", "Eliminar gabinete master");

            // =========================
            // VISOR / REASIGNACIÓN
            // =========================
            yield return P("wf.visor.express", "UTIL_VISOR_EXPRESS", "Visor express workflow");
            yield return P("wf.reasign.user.gestionar", "UTIL_GESTION_REASIGN_USER", "Gestionar reasignación de usuario");

            // =========================
            // VERSIONAMIENTO
            // =========================
            yield return P("wf.ver.version.restaurar", "VER_RESTAURA_VERSION", "Restaurar versión");
            yield return P("wf.ver.version.eliminar", "VER_ELIMINA_VERSION", "Eliminar versión");
            yield return P("wf.ver.version.reemplazar", "VER_REMPLAZA_VERSION", "Reemplazar versión");
            yield return P("wf.ver.master.version.reemplazar", "VER_MASTER_REMPLAZA_VERSION", "Reemplazar versión master");

            // =========================
            // SII 
            // =========================
            yield return P("wf.sii.tarea.registro.ruta", "SII_REGISTRO_TAREA_RUTA", "SII registro tarea ruta");
            yield return P("wf.sii.tarea.registro.flujo", "SII_REGISTRO_TAREA_FLUJO", "SII registro tarea flujo");
            yield return P("wf.sii.tarea.gestion.rue", "SII_GESTION_TAREA_RUE", "SII gestión tarea RUE");
            yield return P("wf.sii.tarea.gestion.virtual", "SII_GESTION_TAREA_VIRTUAL", "SII gestión tarea virtual");
            yield return P("wf.sii.tarea.gestion", "SII_GESTION_TAREA", "SII gestión tarea");
            yield return P("wf.sii.modulo.migracion", "SII_MODULO_MIGRACION", "SII modulo de migración de documentos");

            // =========================
            // CONSULTAS (existe en tu catálogo)
            // =========================
            yield return P("wf.tarea.flujos.consultar", "CONSULTA_FLUJOS_TAREA", "Consultar flujos de tarea");
        }

        private static PermissionMetadata P(string claim, string field, string desc)
            => new()
            {
                Claim = claim,
                Modulo = "WF",
                Table = Table,
                Field = field,
                Description = desc
            };
    }
}
