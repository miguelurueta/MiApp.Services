using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System.Collections.Generic;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata.GD
{
    public static class GestionDocumentalPermissionMetadata
    {
        private const string Table = "remit_dest_interno_perfil_produccion";

        /// <summary>Enumera metadatos de permisos PRODUCCION e identifica el campo persistido de cambio de tipología.</summary>
        /// <returns>Catálogo compatible con los consumidores de metadatos del módulo.</returns>
        public static IEnumerable<PermissionMetadata> All()
        {
            yield return P("gd.produccion.documentos.cambiar-tipologia", "UTIL_PR_UPDATE_TIPOLOGIA", "Cambiar tipología documental");

            // =========================
            // PRODUCCIÓN / DOCUMENTOS
            // =========================
            yield return P("gd.manager.produccion", "Manager_Produccion", "Manager producción");
            yield return P("gd.doc.generar", "Generar_Documento", "Generar documentos");
            yield return P("gd.doc.anular", "Anular_documento", "Anular documentos");
            yield return P("gd.doc.eliminar", "Eliminar_documento", "Eliminar documentos");
            yield return P("gd.doc.almacenar", "Almacenar_Documento", "Almacenar documentos");
            yield return P("gd.doc.radicar.enviar", "Radicar_enviar_documento", "Radicar y enviar documento");

            // =========================
            // ADMINISTRACIÓN
            // =========================
            yield return P("gd.admin.ccd", "GA_ADMINISTRACION_CCD", "Administración CCD");
            yield return P("gd.admin.trd", "GA_ADMINISTRACION_TRD", "Administración TRD");
            yield return P("gd.admin.tvd", "GA_ADMINISTRACION_TVD", "Administración TVD");
            yield return P("gd.admin.organica", "GA_ADMINISTRACION_ORGANICA", "Administración orgánica");
            yield return P("gd.admin.estructura.archivo", "GA_ADMINISTRACION_ESTRUCTURA_ARCHIVO", "Administración estructura archivo");
            yield return P("gd.admin.instrumento", "GA_ADMINISTRACION_INSTRUMENTO", "Administración instrumento");

            // =========================
            // GESTIÓN
            // =========================
            yield return P("gd.gestion.expediente", "GESTION_EXPEDIENTE", "Gestión de expedientes");
            yield return P("gd.gestion.fisica", "GESTION_FISICA", "Gestión física");
            yield return P("gd.gestion.unidad.conservacion", "GESTION_UNIDAD_CONSERVACION", "Gestión unidad conservación");
            yield return P("gd.manager.configuracion", "GA_MANAGER_CONFIGURACION", "Manager configuración");
            yield return P("gd.manager.gestion", "GA_MANAGER_GESTION", "Manager gestión");
            yield return P("gd.produccion.manager", "PRODUCCION_MANAGER", "Manager producción");
            yield return P("gd.archivo.prestamo", "GA_PRESTAMO_ARCHIVO", "Manager producción");
            
            // =========================
            // DOCUMENTOS
            // =========================
            yield return P("gd.doc.registrar", "GA_REGISTRA_DOCUMENTOS", "Registrar documentos");
            yield return P("gd.doc.editar", "GA_EDITA_DOCUMENTOS", "Editar documentos");
            yield return P("gd.doc.archivar", "GA_ARCHIVA_DOCUMENTOS", "Archivar documentos");
            yield return P("gd.doc.clasificar", "GA_CLASIFICA_DOCUMENTOS", "Clasificar documentos");
            yield return P("gd.doc.trd.aplicar", "GA_APLICATRD_DOCUMENTOS", "Aplicar TRD documentos");
            yield return P("gd.doc.trasladar", "GA_TRANSLADO_DOCUMENTOS", "Trasladar documentos");
            yield return P("gd.doc.asignar.uc", "GA_ASIGNA_UNIDAD_CONSERVACION_DOCUMENTOS", "Asignar UC a documentos");
            yield return P("gd.doc.asignar.exp", "GA_ASIGNA_EXPEDIENTE_DOCUMENTOS", "Asignar expediente a documentos");
            yield return P("gd.doc.seleccionar.clase", "GA_SELECCIONA_CLASE_DOCUMENTOS", "Seleccionar clase documento");
            yield return P("gd.doc.eliminar.registro", "GA_ELIMINA_DOCUMENTOS", "Eliminar registro documento");

            // =========================
            // EXPEDIENTES
            // =========================
            yield return P("gd.exp.registrar", "REGISTRA_EXPEDIENTES", "Registrar expedientes");
            yield return P("gd.exp.editar", "EDITA_EXPEDIENTES", "Editar expedientes");
            yield return P("gd.exp.eliminar", "ELIMINA_EXPEDIENTES", "Eliminar expedientes");
            yield return P("gd.exp.archivar", "ARCHIVA_EXPEDIENTES", "Archivar expedientes");
            yield return P("gd.exp.trd.aplicar", "APLICATRD_EXPEDIENTES", "Aplicar TRD expedientes");
            yield return P("gd.exp.trasladar", "TRANSLADO_EXPEDIENTES", "Trasladar expedientes");
            yield return P("gd.exp.clasificar", "GA_CLASIFICA_EXPEDIENTES", "Clasificar expedientes");

            // =========================
            // UNIDAD DE CONSERVACIÓN
            // =========================
            yield return P("gd.uc.registrar", "REGISTRA_UNIDAD_CONSERVACION", "Registrar unidad conservación");
            yield return P("gd.uc.editar", "EDITA_UNIDAD_CONSERVACION", "Editar unidad conservación");
            yield return P("gd.uc.eliminar", "ELIMINA_UNIDAD_CONSERVACION", "Eliminar unidad conservación");
            yield return P("gd.uc.archivar", "ARCHIVA_UNIDAD_CONSERVACION", "Archivar unidad conservación");
            yield return P("gd.uc.trd.aplicar", "APLICATRD_UNIDAD_CONSERVACION", "Aplicar TRD UC");
            yield return P("gd.uc.trasladar", "TRANSLADO_UNIDAD_CONSERVACION", "Trasladar unidad conservación");
            yield return P("gd.uc.clasificar", "GA_CLASIFICA_UNIDAD_CONSERVACION", "Clasificar unidad conservación");

            // =========================
            // CONSULTAS
            // =========================
            yield return P("gd.consulta.expediente", "CONSULTA_EXPEDIENTE", "Consultar expediente");
            yield return P("gd.consulta.trd", "CONSULTA_TABLA_RETENCION", "Consultar TRD");
            yield return P("gd.consulta.ccd", "CONSULTA_CUADRO_CLASIFICACION", "Consultar CCD");

            // =========================
            // FIRMA
            // =========================
            yield return P("gd.firma.digital", "FIRMA_DIGITAL_DOCUMENTO_GD", "Firma digital documento GD");
            yield return P("gd.firma.master.elimina.documento", "GA_ELIMINA_DOCUMENTOS", "Eliminar documento firmado");
            yield return P("gd.firma.master.elimina.registro", "GA_ELIMINA_DOCUMENTOS", "Eliminar registro firmado");

            // =========================
            // VISOR
            // =========================
            yield return P("gd.visor.express", "UTIL_VISOR_EXPRESS_DOCUARCHI", "Visor express GD");

            // =========================
            // MIGRACIÓN
            // =========================
            yield return P("gd.migra.consulta", "UTIL_MODULO_CONSULTA_MIGRA_FORMATO_ARCHIVO", "Consulta documentos migrados");
            yield return P("gd.mig.ejecuta.formato", "UTIL_MODULO_MIGRA_FORMATO_ARCHIVO", "Ejecutar migración formato");
            yield return P("gd.mig.load.formato", "UTIL_MIGRA_LOAD_FORMATO_ARCHIVO", "Carga migración formato");
            yield return P("gd.mig.migra.formato", "UTIL_MIGRA_FORMATO_ARCHIVO", "Migrar formato archivo");
            yield return P("gd.mig.version.reemplazar", "UTIL_MIGRA_REMPLAZA_VERSION_DOCUMENTO", "Reemplazar versión documento");
            yield return P("gd.mig.auto.vincula.doc.exp", "UTIL_MIGRA_FORMATO_ARCHIVO", "Vinculación automática doc-exp");
            yield return P("gd.mig.update.tipologia", "UTIL_MIGRA_UPDATE_TIPOLOGIA", "Actualizar tipología");
            yield return P("gd.mig.update.indice.batch", "UTIL_MIGRA_FORMATO_ARCHIVO", "Actualizar índice batch");

            // =========================
            // VERSIONAMIENTO
            // =========================
            yield return P("gd.ver.version.eliminar", "UTIL_MIGRA_REMPLAZA_VERSION_DOCUMENTO", "Eliminar versión");
            yield return P("gd.ver.version.reemplazar", "UTIL_MIGRA_REMPLAZA_VERSION_DOCUMENTO", "Reemplazar versión");
            yield return P("gd.ver.version.restaurar", "UTIL_MIGRA_REMPLAZA_VERSION_DOCUMENTO", "Restaurar versión");

            // =========================
            // MENSAJERÍA / CORRESPONDENCIA
            // =========================
            yield return P("gd.mensajeria.perfil", "GA_OPCIONGESTION", "Perfil mensajería");
            yield return P("gd.cor.archiva.tramite", "UTILGCOROptionHCarchivaTramite", "Archivar trámite correspondencia");
            yield return P("gd.masterinterno.radicar.enviar", "Radicar_enviar_documento_master_interno", "Radicar enviar master interno");
        }

        private static PermissionMetadata P(string claim, string field, string desc)
            => new()
            {
                Claim = claim,
                Modulo = "GD",
                Table = Table,
                Field = field,
                Description = desc
            };
    }
}
