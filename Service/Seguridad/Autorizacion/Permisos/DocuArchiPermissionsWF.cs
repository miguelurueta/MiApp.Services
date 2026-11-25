using Newtonsoft.Json.Serialization;
using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Permisos
{
    
    public static class DocuArchiPermissionsWF
    {
        public const string CAMBIAR_TIPOLOGIA_DOCUMENTAL = "wf.documentos.cambiar-tipologia";

        public const string SELECCION_MANUAL = "wf.seleccion.manual";
        public const string SELECCION_AUTOMATICO = "wf.seleccion.automatico";
        public const string ACTUALIZAR_IMAGEN = "wf.imagen.actualizar";
        public const string DATOS_EXTERNOS = "wf.datos.externos";
        public const string INTERACTUAR_APLICACIONES = "wf.interactuar.apps";
        public const string INTERACTUAR_MENSAJERIA = "wf.interactuar.mensajeria";
        public const string INTERACTUAR_ALERTAS = "wf.interactuar.alertas";
        public const string EDITAR_INDICE_IMAGEN = "wf.imagen.indice.editar";
        public const string CAMBIO_RUTA = "wf.ruta.cambiar";
        public const string INTERACTUAR_ANOTACIONES = "wf.anotaciones.interactuar";
        public const string INTERACTUAR_PENDIENTE = "wf.pendiente.interactuar";

        public const string AGREGAR_FIRMA = "wf.firma.agregar";
        public const string AGREGAR_STAMP = "wf.stamp.agregar";

        public const string ADJUNTAR_IMAGENES_USUARIO = "wf.imagen.adjuntar.usuario";
        public const string IMPRIMIR_IMAGENES = "wf.imagen.imprimir";
        public const string EJECUTAR_CODIGO_DEFAULT = "wf.codigo.default.ejecutar";
        public const string ADJUNTAR_IMAGENES_PREDETERMINADA = "wf.imagen.adjuntar.predeterminada";
        public const string ADJUNTAR_SELLO = "wf.sello.adjuntar";

        public const string CAMBIO_USUARIO = "wf.usuario.cambiar";
        public const string RECUPERAR_TAREA = "wf.tarea.recuperar";
        public const string UNIR_TAREA = "wf.tarea.unir";
        public const string DUPLICAR_DOCUMENTO = "wf.documento.duplicar";

        public const string AGREGAR_DOCUMENTO_LIBRE = "wf.documento.agregar.libre";
        public const string AGREGAR_DOCUMENTO_TRD = "wf.documento.agregar.trd";
        public const string EDITAR_INDICE_WORKFLOW = "wf.indice.editar";

        public const string SELECCIONA_ACTIVIDAD_AREA = "wf.actividad.seleccionar.area";
        public const string SELECCIONA_ACTIVIDAD_USUARIO = "wf.actividad.seleccionar.usuario";
        public const string REASIGNA_TAREA = "wf.tarea.reasignar";

        public const string RESPUESTA_LIBRE = "wf.respuesta.libre";
        public const string COMPARTE_USUARIO_INTERNO = "wf.compartir.usuario.interno";
        public const string COMPARTE_CORREO = "wf.compartir.email";

        public const string ESTADO_PENDIENTE_APROBACION = "wf.estado.pendiente.aprobacion";
        public const string LISTA_ESTADO_PENDIENTE_APROBACION = "wf.lista.pendiente.aprobacion";

        public const string RESPUESTA_TRAMITE = "wf.respuesta.tramite";
        public const string REASIGNA_RESPUESTA_TRAMITE = "wf.respuesta.tramite.reasignar";

        public const string CAMBIA_FLUJO_TRABAJO = "wf.flujo.cambiar";
        public const string GESTION_FLUJOS_TRABAJO = "wf.flujo.gestionar";
        public const string REVERSA_RESPUESTA = "wf.respuesta.reversar";

        public const string UTIL_PAGINACION = "wf.util.paginacion";
        public const string COPIA_ESTRUCTURA_PRODUCCION = "wf.util.copia.estructura.produccion";
        public const string RELACIONA_EXPEDIENTE = "wf.util.relaciona.expediente";
        public const string UTIL_ITER_PENDIENTE = "wf.util.iter.pendiente";

        public const string FIRMA_DIGITAL_DOCUMENTO_WF = "wf.firma.digital";

        public const string DEVOLVER_TAREA = "wf.tarea.devolver";
        public const string EXPORTA_GABINETE = "wf.gabinete.exportar";
        public const string MASTER_ELIMINA_GABINETE = "wf.gabinete.master.eliminar";

        public const string REASIGNA_TAREA_WORKFLOW = "wf.tarea.workflow.reasignar";
        public const string REASIGNA_TAREA_WORKFLOW_SII = "wf.tarea.workflow.reasignar.sii";

        public const string COPIA_DOCUMENTO_EXPEDIENTE = "wf.doc.copia.expediente";

        public const string ACTUALIZA_INDICE_BATCH = "wf.indice.batch.actualizar";

        public const string UTIL_VISOR_EXPRESS = "wf.visor.express";
        public const string UTIL_SAVE_DOCUMENT = "wf.documento.guardar";
        public const string UTIL_GESTION_REASIGN_USER = "wf.reasign.user.gestionar";
        public const string UTIL_ASIGNA_TAREA = "wf.tarea.asignar";

        public const string VER_RESTAURA_VERSION = "wf.ver.version.restaurar";
        public const string VER_ELIMINA_VERSION = "wf.ver.version.eliminar";
        public const string VER_REMPLAZA_VERSION = "wf.ver.version.reemplazar";
        public const string VER_MASTER_REMPLAZA_VERSION = "wf.ver.master.version.reemplazar";

        public const string SII_REGISTRO_TAREA_RUTA = "wf.sii.tarea.registro.ruta";
        public const string SII_REGISTRO_TAREA_FLUJO = "wf.sii.tarea.registro.flujo";
        public const string SII_GESTION_TAREA_RUE = "wf.sii.tarea.gestion.rue";
        public const string SII_GESTION_TAREA_VIRTUAL = "wf.sii.tarea.gestion.virtual";
        public const string SII_GESTION_TAREA = "wf.sii.tarea.gestion";

        public const string CONSULTA_FLUJOS_TAREA = "wf.tarea.flujos.consultar";
        public const string SII_MODULO_MIGRACION = "wf.sii.modulo.migracion";
    }

}
