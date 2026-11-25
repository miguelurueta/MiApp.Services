using System;
using System.Collections.Generic;
using System.Text;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Permisos
{

    public static class DocuArchiPermissionsGD
    {
        public const string CAMBIAR_TIPOLOGIA_DOCUMENTAL = "gd.produccion.documentos.cambiar-tipologia";

        // Base / Producción
        public const string GA_MANAGER_PRODUCCION = "gd.manager.produccion";
        public const string GA_GENERAR_DOCUMENTO = "gd.doc.generar";
        public const string GA_ANULAR_DOCUMENTO = "gd.doc.anular";
        public const string GA_ELIMINAR_DOCUMENTO = "gd.doc.eliminar";
        public const string GA_ALMACENAR_DOCUMENTO = "gd.doc.almacenar";
        public const string GA_RADICAR_ENVIAR_DOCUMENTO = "gd.doc.radicar.enviar";
        public const string GA_MANAGER_CONFIGURACION = "gd.manager.configuracion";
        public const string GA_MANAGER_GESTION = "gd.manager.gestion";

        // Unidad de conservación
        public const string GA_REGISTRA_UNIDAD_CONSERVACION = "gd.uc.registrar";
        public const string GA_EDITA_UNIDAD_CONSERVACION = "gd.uc.editar";
        public const string GA_ELIMINA_UNIDAD_CONSERVACION = "gd.uc.eliminar";
        public const string GA_ARCHIVA_UNIDAD_CONSERVACION = "gd.uc.archivar";
        public const string GA_APLICA_TRD_UNIDAD_CONSERVACION = "gd.uc.trd.aplicar";
        public const string GA_TRANSLADO_UNIDAD_CONSERVACION = "gd.uc.trasladar";

        // Expedientes
        public const string GA_REGISTRA_EXPEDIENTES = "gd.exp.registrar";
        public const string GA_EDITA_EXPEDIENTES = "gd.exp.editar";
        public const string GA_ELIMINA_EXPEDIENTES = "gd.exp.eliminar";
        public const string GA_ARCHIVA_EXPEDIENTES = "gd.exp.archivar";
        public const string GA_APLICA_TRD_EXPEDIENTES = "gd.exp.trd.aplicar";
        public const string GA_TRANSLADO_EXPEDIENTES = "gd.exp.trasladar";

        // Documentos
        public const string GA_REGISTRA_DOCUMENTOS = "gd.doc.registrar";
        public const string GA_EDITA_DOCUMENTOS = "gd.doc.editar";
        public const string GA_ELIMINA_DOCUMENTOS = "gd.doc.eliminar.registro";
        public const string GA_ARCHIVA_DOCUMENTOS = "gd.doc.archivar";
        public const string GA_APLICA_TRD_DOCUMENTOS = "gd.doc.trd.aplicar";
        public const string GA_TRANSLADO_DOCUMENTOS = "gd.doc.trasladar";

        // Otros
        public const string GA_PRESTAMO_ARCHIVO = "gd.archivo.prestamo";
        public const string GA_CLASIFICA_DOCUMENTOS = "gd.doc.clasificar";
        public const string GA_ASIGNA_UC_DOCUMENTOS = "gd.doc.asignar.uc";
        public const string GA_ASIGNA_EXP_DOCUMENTOS = "gd.doc.asignar.exp";
        public const string GA_SELECCIONA_CLASE_DOCUMENTOS = "gd.doc.seleccionar.clase";
        public const string GA_CLASIFICA_UC = "gd.uc.clasificar";
        public const string GA_CLASIFICA_EXP = "gd.exp.clasificar";

        // Mensajería (está en tabla aunque no lo usabas)
        public const string PERFIL_USUARIO_MENSAJERIA = "gd.mensajeria.perfil";

        // Administración
        public const string ADMIN_ORGANICA = "gd.admin.organica";
        public const string ADMIN_ESTRUCTURA_ARCHIVO = "gd.admin.estructura.archivo";
        public const string ADMIN_TRD = "gd.admin.trd";
        public const string ADMIN_TVD = "gd.admin.tvd";
        public const string ADMIN_CCD = "gd.admin.ccd";
        public const string ADMIN_INSTRUMENTO = "gd.admin.instrumento";

        // Producción/gestión/consulta
        public const string PRODUCCION_MANAGER = "gd.produccion.manager";
        public const string GESTION_FISICA = "gd.gestion.fisica";
        public const string GESTION_EXPEDIENTE = "gd.gestion.expediente";
        public const string GESTION_UC = "gd.gestion.unidad.conservacion";
        public const string CONSULTA_EXPEDIENTE = "gd.consulta.expediente";
        public const string CONSULTA_CUADRO_CLASIFICACION = "gd.consulta.ccd";
        public const string CONSULTA_TABLA_RETENCION = "gd.consulta.trd";

        // Firma / Master interno
        public const string FIRMA_DIGITAL_DOCUMENTO_GD = "gd.firma.digital";
        public const string RADICAR_ENVIAR_MASTER_INTERNO = "gd.masterinterno.radicar.enviar";

        // Visor express (agregado semántico)
        public const string VISOR_EXPRESS = "gd.visor.express";

        // Migración (módulo)
        public const string MIG_CONSULTA_FORMATO_ARCHIVO = "gd.migra.consulta";
        public const string MIG_MIGRA_FORMATO_ARCHIVO = "gd.mig.migra.formato";
        public const string MIG_EJECUTA_FORMATO_ARCHIVO = "gd.mig.ejecuta.formato";
        public const string MIG_LOAD_FORMATO_ARCHIVO = "gd.mig.load.formato";
        public const string MIG_REMPLAZA_VERSION_DOCUMENTO = "gd.mig.version.reemplazar";
        public const string MIG_AUTO_VINCULA_DOC_EXPEDIENTE = "gd.mig.auto.vincula.doc.exp";
        public const string MIG_UPDATE_TIPOLOGIA = "gd.mig.update.tipologia";
        public const string MIG_UPDATE_INDICE_BATCH = "gd.mig.update.indice.batch";

        // Visores: restaurar/eliminar/reemplazar versiones (agregados semánticos)
        public const string VER_RESTAURA_VERSION = "gd.ver.version.restaurar";
        public const string VER_ELIMINA_VERSION = "gd.ver.version.eliminar";
        public const string VER_REMPLAZA_VERSION = "gd.ver.version.reemplazar";

        // Firma: limpieza master
        public const string FIR_MASTER_ELIMINA_DOCUMENTO = "gd.firma.master.elimina.documento";
        public const string FIR_MASTER_ELIMINA_REGISTRO = "gd.firma.master.elimina.registro";

        // Correspondencia
        public const string COR_ARCHIVA_TRAMITE = "gd.cor.archiva.tramite";

        // Contexto historico de respuestas
        public const string GCOR_CTX_HIST_INDEX_ESTADO = "gcor.ctxhist.index.estado";
        public const string GCOR_CTX_HIST_INDEX_REINDEXAR = "gcor.ctxhist.index.reindexar";
        public const string GCOR_CTX_HIST_INDEX_OPERAR = "gcor.ctxhist.index.operar";
    }
}
