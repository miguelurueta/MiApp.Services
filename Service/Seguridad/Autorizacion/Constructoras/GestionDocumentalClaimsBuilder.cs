using System;
using System.Collections.Generic;
using System.Text;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using System.Security.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras
{
    public sealed class GestionDocumentalClaimsBuilder
    {
        /// <summary>Construye los permisos del perfil PRODUCCION; solo el flag 1 concede la capacidad de su módulo.</summary>
        /// <param name="p">Perfil leído por servidor al iniciar o renovar la sesión del módulo.</param>
        /// <returns>Claims independientes, conservando los permisos históricos y Migración.</returns>
        public IEnumerable<Claim> Build(RemitDestInternoPerfilProduccion p)
        {
            var claims = new List<Claim>();
            void Add(int flag, string perm) { if (flag == 1) claims.Add(new Claim(DocuArchiClaimTypes.permisos, perm)); }

            Add(p.Manager_Produccion, DocuArchiPermissionsGD.GA_MANAGER_PRODUCCION);
            Add(p.Generar_Documento, DocuArchiPermissionsGD.GA_GENERAR_DOCUMENTO);
            Add(p.Anular_documento, DocuArchiPermissionsGD.GA_ANULAR_DOCUMENTO);
            Add(p.Eliminar_documento, DocuArchiPermissionsGD.GA_ELIMINAR_DOCUMENTO);
            Add(p.Almacenar_Documento, DocuArchiPermissionsGD.GA_ALMACENAR_DOCUMENTO);
            Add(p.Radicar_enviar_documento, DocuArchiPermissionsGD.GA_RADICAR_ENVIAR_DOCUMENTO);
            Add(p.MANAGER_CONFIGURACION, DocuArchiPermissionsGD.GA_MANAGER_CONFIGURACION);
            Add(p.MANAGER_GESTION, DocuArchiPermissionsGD.GA_MANAGER_GESTION);

            Add(p.REGISTRA_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_REGISTRA_UNIDAD_CONSERVACION);
            Add(p.EDITA_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_EDITA_UNIDAD_CONSERVACION);
            Add(p.ELIMINA_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_ELIMINA_UNIDAD_CONSERVACION);
            Add(p.ARCHIVA_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_ARCHIVA_UNIDAD_CONSERVACION);
            Add(p.APLICATRD_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_APLICA_TRD_UNIDAD_CONSERVACION);
            Add(p.TRANSLADO_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_TRANSLADO_UNIDAD_CONSERVACION);

            Add(p.REGISTRA_EXPEDIENTES, DocuArchiPermissionsGD.GA_REGISTRA_EXPEDIENTES);
            Add(p.EDITA_EXPEDIENTES, DocuArchiPermissionsGD.GA_EDITA_EXPEDIENTES);
            Add(p.ELIMINA_EXPEDIENTES, DocuArchiPermissionsGD.GA_ELIMINA_EXPEDIENTES);
            Add(p.ARCHIVA_EXPEDIENTES, DocuArchiPermissionsGD.GA_ARCHIVA_EXPEDIENTES);
            Add(p.APLICATRD_EXPEDIENTES, DocuArchiPermissionsGD.GA_APLICA_TRD_EXPEDIENTES);
            Add(p.TRANSLADO_EXPEDIENTES, DocuArchiPermissionsGD.GA_TRANSLADO_EXPEDIENTES);

            Add(p.REGISTRA_DOCUMENTOS, DocuArchiPermissionsGD.GA_REGISTRA_DOCUMENTOS);
            Add(p.EDITA_DOCUMENTOS, DocuArchiPermissionsGD.GA_EDITA_DOCUMENTOS);
            Add(p.ELIMINA_DOCUMENTOS, DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS);
            Add(p.ARCHIVA_DOCUMENTOS, DocuArchiPermissionsGD.GA_ARCHIVA_DOCUMENTOS);
            Add(p.APLICATRD_DOCUMENTOS, DocuArchiPermissionsGD.GA_APLICA_TRD_DOCUMENTOS);
            Add(p.TRANSLADO_DOCUMENTOS, DocuArchiPermissionsGD.GA_TRANSLADO_DOCUMENTOS);

            Add(p.PRESTAMO_ARCHIVO, DocuArchiPermissionsGD.GA_PRESTAMO_ARCHIVO);
            Add(p.CLASIFICA_DOCUMENTOS, DocuArchiPermissionsGD.GA_CLASIFICA_DOCUMENTOS);
            Add(p.ASIGNA_UNIDAD_CONSERVACION_DOCUMENTOS, DocuArchiPermissionsGD.GA_ASIGNA_UC_DOCUMENTOS);
            Add(p.ASIGNA_EXPEDIENTE_DOCUMENTOS, DocuArchiPermissionsGD.GA_ASIGNA_EXP_DOCUMENTOS);
            Add(p.SELECCIONA_CLASE_DOCUMENTOS, DocuArchiPermissionsGD.GA_SELECCIONA_CLASE_DOCUMENTOS);
            Add(p.CLASIFICA_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GA_CLASIFICA_UC);
            Add(p.CLASIFICA_EXPEDIENTES, DocuArchiPermissionsGD.GA_CLASIFICA_EXP);

            Add(p.PERFIL_USUARIO_MENSAJERIA, DocuArchiPermissionsGD.PERFIL_USUARIO_MENSAJERIA);

            Add(p.ADMINISTRACION_ORGANICA, DocuArchiPermissionsGD.ADMIN_ORGANICA);
            Add(p.ADMINISTRACION_ESTRUCTURA_ARCHIVO, DocuArchiPermissionsGD.ADMIN_ESTRUCTURA_ARCHIVO);
            Add(p.ADMINISTRACION_TRD, DocuArchiPermissionsGD.ADMIN_TRD);
            Add(p.ADMINISTRACION_TVD, DocuArchiPermissionsGD.ADMIN_TVD);
            Add(p.ADMINISTRACION_CCD, DocuArchiPermissionsGD.ADMIN_CCD);
            Add(p.ADMINISTRACION_INSTRUMENTO, DocuArchiPermissionsGD.ADMIN_INSTRUMENTO);

            Add(p.PRODUCCION_MANAGER, DocuArchiPermissionsGD.PRODUCCION_MANAGER);
            Add(p.GESTION_FISICA, DocuArchiPermissionsGD.GESTION_FISICA);
            Add(p.GESTION_EXPEDIENTE, DocuArchiPermissionsGD.GESTION_EXPEDIENTE);
            Add(p.GESTION_UNIDAD_CONSERVACION, DocuArchiPermissionsGD.GESTION_UC);
            Add(p.CONSULTA_EXPEDIENTE, DocuArchiPermissionsGD.CONSULTA_EXPEDIENTE);
            Add(p.CONSULTA_CUADRO_CLASIFICACION, DocuArchiPermissionsGD.CONSULTA_CUADRO_CLASIFICACION);
            Add(p.CONSULTA_TABLA_RETENCION, DocuArchiPermissionsGD.CONSULTA_TABLA_RETENCION);

            Add(p.FIRMA_DIGITAL_DOCUMENTO_GD, DocuArchiPermissionsGD.FIRMA_DIGITAL_DOCUMENTO_GD);
            Add(p.Radicar_enviar_documento_master_interno, DocuArchiPermissionsGD.RADICAR_ENVIAR_MASTER_INTERNO);

            // Visor express: agregado semántico
            if (p.UTIL_VISOR_EXPRESS_PRODUCION == 1 ||
                p.UTIL_VISOR_EXPRESS_APROBACION == 1 ||
                p.UTIL_VISOR_EXPRESS_EXPEDIENTE == 1 ||
                p.UTIL_VISOR_EXPRESS_CONSULTAS == 1 ||
                p.UTIL_VISOR_EXPRESS_DOCUARCHI == 1)
            {
                claims.Add(new Claim(DocuArchiClaimTypes.permisos, DocuArchiPermissionsGD.VISOR_EXPRESS));
            }

            Add(p.UTIL_MODULO_CONSULTA_MIGRA_FORMATO_ARCHIVO, DocuArchiPermissionsGD.MIG_CONSULTA_FORMATO_ARCHIVO);
            Add(p.UTIL_MODULO_MIGRA_FORMATO_ARCHIVO, DocuArchiPermissionsGD.MIG_MIGRA_FORMATO_ARCHIVO);
            Add(p.UTIL_MIGRA_FORMATO_ARCHIVO, DocuArchiPermissionsGD.MIG_EJECUTA_FORMATO_ARCHIVO);
            Add(p.UTIL_MIGRA_LOAD_FORMATO_ARCHIVO, DocuArchiPermissionsGD.MIG_LOAD_FORMATO_ARCHIVO);
            Add(p.UTIL_MIGRA_REMPLAZA_VERSION_DOCUMENTO, DocuArchiPermissionsGD.MIG_REMPLAZA_VERSION_DOCUMENTO);
            Add(p.UTIL_MIG_AUTO_VINCULA_DOC_EXPEDIENTE, DocuArchiPermissionsGD.MIG_AUTO_VINCULA_DOC_EXPEDIENTE);
            Add(p.UTIL_MIGRA_UPDATE_TIPOLOGIA, DocuArchiPermissionsGD.MIG_UPDATE_TIPOLOGIA);
            Add(p.UTIL_MIGRA_UPDATE_INDICE_BATCH, DocuArchiPermissionsGD.MIG_UPDATE_INDICE_BATCH);

            // Visores versionado: agregados semánticos por familia
            if (p.UTIL_VER_MIG_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1 ||
                p.UTIL_VER_PR_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1 ||
                p.UTIL_VER_DA_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1 ||
                p.UTIL_VER_RA_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1 ||
                p.UTIL_VER_COR_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1 ||
                p.UTIL_VER_MASTER_RESTAURA_VERSION_DOCUMENTO_GABINETE == 1)
                claims.Add(new Claim(DocuArchiClaimTypes.permisos, DocuArchiPermissionsGD.VER_RESTAURA_VERSION));

            if (p.UTIL_VER_MIG_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_PR_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_DA_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_RA_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_COR_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_CON_MIGRA_ELIMINA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_MASTER_ELIMINA_VERSION_DOCUMENTO == 1)
                claims.Add(new Claim(DocuArchiClaimTypes.permisos, DocuArchiPermissionsGD.VER_ELIMINA_VERSION));

            if (p.UTIL_VER_MIG_REMPLAZA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_PR_REMPLAZA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_DA_REMPLAZA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_RA_REMPLAZA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_COR_REMPLAZA_VERSION_DOCUMENTO == 1 ||
                p.UTIL_VER_MASTER_REMPLAZA_VERSION_DOCUMENTO == 1)
                claims.Add(new Claim(DocuArchiClaimTypes.permisos, DocuArchiPermissionsGD.VER_REMPLAZA_VERSION));

            Add(p.UTIL_FIR_MASTER_ELIMINA_DOCUMENTO, DocuArchiPermissionsGD.FIR_MASTER_ELIMINA_DOCUMENTO);
            Add(p.UTIL_FIR_MASTER_ELIMINA_REGISTRO_FIRMA, DocuArchiPermissionsGD.FIR_MASTER_ELIMINA_REGISTRO);

            Add(p.UTILGCOROptionHCarchivaTramite, DocuArchiPermissionsGD.COR_ARCHIVA_TRAMITE);
            Add(p.UTIL_GCOR_CTX_HIST_INDEX_ESTADO, DocuArchiPermissionsGD.GCOR_CTX_HIST_INDEX_ESTADO);
            Add(p.UTIL_GCOR_CTX_HIST_INDEX_REINDEXAR, DocuArchiPermissionsGD.GCOR_CTX_HIST_INDEX_REINDEXAR);
            Add(p.UTIL_GCOR_CTX_HIST_INDEX_OPERAR, DocuArchiPermissionsGD.GCOR_CTX_HIST_INDEX_OPERAR);

            Add(p.UTIL_PR_UPDATE_TIPOLOGIA, DocuArchiPermissionsGD.CAMBIAR_TIPOLOGIA_DOCUMENTAL);

            return claims;
        }
    }

}
