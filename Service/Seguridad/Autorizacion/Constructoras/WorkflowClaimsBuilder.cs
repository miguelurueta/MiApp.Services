using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras
{
    public sealed class WorkflowClaimsBuilder
    {
        /// <summary>Construye los permisos del perfil WORKFLOW; solo el flag 1 concede la capacidad de su módulo.</summary>
        /// <param name="p">Perfil leído por servidor al iniciar o renovar la sesión del módulo.</param>
        /// <returns>Claims independientes, conservando los permisos históricos y Migración.</returns>
        public IEnumerable<Claim> Build(PermisosUsuarioWorkflow p)
        {
            var claims = new List<Claim>();
            void Add(int flag, string perm) { if (flag == 1) claims.Add(new Claim(DocuArchiClaimTypes.permisos, perm)); }

            Add(p.Seleccion_Manual, DocuArchiPermissionsWF.SELECCION_MANUAL);
            Add(p.Seleccion_Automatico, DocuArchiPermissionsWF.SELECCION_AUTOMATICO);
            Add(p.Actualizar_Imagen, DocuArchiPermissionsWF.ACTUALIZAR_IMAGEN);
            Add(p.Datos_Externos, DocuArchiPermissionsWF.DATOS_EXTERNOS);
            Add(p.Interactuar_Aplicaciones, DocuArchiPermissionsWF.INTERACTUAR_APLICACIONES);
            Add(p.Interactuar_Mensajeria, DocuArchiPermissionsWF.INTERACTUAR_MENSAJERIA);
            Add(p.Interactuar_Alertas, DocuArchiPermissionsWF.INTERACTUAR_ALERTAS);
            Add(p.Editar_Indice_Imagen, DocuArchiPermissionsWF.EDITAR_INDICE_IMAGEN);
            Add(p.Cambio_Ruta, DocuArchiPermissionsWF.CAMBIO_RUTA);
            Add(p.Interactuar_Anotaciones, DocuArchiPermissionsWF.INTERACTUAR_ANOTACIONES);
            Add(p.Interactuar_Pendiente, DocuArchiPermissionsWF.INTERACTUAR_PENDIENTE);

            Add(p.Agregar_Firma, DocuArchiPermissionsWF.AGREGAR_FIRMA);
            Add(p.Agregar_Stamp, DocuArchiPermissionsWF.AGREGAR_STAMP);

            Add(p.Adjuntar_Imagenes_usuario, DocuArchiPermissionsWF.ADJUNTAR_IMAGENES_USUARIO);
            Add(p.Imprimir_Imagenes, DocuArchiPermissionsWF.IMPRIMIR_IMAGENES);
            Add(p.Ejecutar_Codigo_Default, DocuArchiPermissionsWF.EJECUTAR_CODIGO_DEFAULT);
            Add(p.Adjuntar_Imagenes_predeterminada, DocuArchiPermissionsWF.ADJUNTAR_IMAGENES_PREDETERMINADA);
            Add(p.Adjuntar_Sello, DocuArchiPermissionsWF.ADJUNTAR_SELLO);

            Add(p.Cambio_Usuario, DocuArchiPermissionsWF.CAMBIO_USUARIO);
            Add(p.Recuperar_Tarea, DocuArchiPermissionsWF.RECUPERAR_TAREA);
            Add(p.Unir_Tarea, DocuArchiPermissionsWF.UNIR_TAREA);
            Add(p.Duplicar_documento, DocuArchiPermissionsWF.DUPLICAR_DOCUMENTO);

            Add(p.Agregar_documento_libre, DocuArchiPermissionsWF.AGREGAR_DOCUMENTO_LIBRE);
            Add(p.Agregar_documento_trd, DocuArchiPermissionsWF.AGREGAR_DOCUMENTO_TRD);
            Add(p.Editar_Indice_Workflow, DocuArchiPermissionsWF.EDITAR_INDICE_WORKFLOW);

            Add(p.SELECIONA_ACTIVIDAD_AREA_WORKFLOW, DocuArchiPermissionsWF.SELECCIONA_ACTIVIDAD_AREA);
            Add(p.SELECIONA_ACTIVIDAD_USUARIO_WORKFLOW, DocuArchiPermissionsWF.SELECCIONA_ACTIVIDAD_USUARIO);
            Add(p.REASIGNA_TAREA, DocuArchiPermissionsWF.REASIGNA_TAREA);

            Add(p.RESPUESTA_LIBRE, DocuArchiPermissionsWF.RESPUESTA_LIBRE);
            Add(p.COMPARTE_USUARIO_INTERNO, DocuArchiPermissionsWF.COMPARTE_USUARIO_INTERNO);
            Add(p.COMPARTE_CORREO_ELECTRONICO, DocuArchiPermissionsWF.COMPARTE_CORREO);

            Add(p.ESTADO_PENDIENTE_APROBACION, DocuArchiPermissionsWF.ESTADO_PENDIENTE_APROBACION);
            Add(p.LISTA_ESTADO_PENDIENTE_APROBACION, DocuArchiPermissionsWF.LISTA_ESTADO_PENDIENTE_APROBACION);

            Add(p.RESPUESTA_TRAMITE, DocuArchiPermissionsWF.RESPUESTA_TRAMITE);
            Add(p.REASIGNA_RESPUESTA_TRAMITE, DocuArchiPermissionsWF.REASIGNA_RESPUESTA_TRAMITE);

            Add(p.CAMBIA_FLUJO_TRABAJO, DocuArchiPermissionsWF.CAMBIA_FLUJO_TRABAJO);
            Add(p.GESTION_FLUJOS_TRABAJO, DocuArchiPermissionsWF.GESTION_FLUJOS_TRABAJO);
            Add(p.REVERSA_RESPUESTA, DocuArchiPermissionsWF.REVERSA_RESPUESTA);

            Add(p.UTIL_PAGINACION, DocuArchiPermissionsWF.UTIL_PAGINACION);
            Add(p.COPIA_ESTRUCTURA_PRODUCION, DocuArchiPermissionsWF.COPIA_ESTRUCTURA_PRODUCCION);
            Add(p.RELACIONA_EXPEDIENTE, DocuArchiPermissionsWF.RELACIONA_EXPEDIENTE);
            Add(p.UTIL_ITER_PENDIENTE, DocuArchiPermissionsWF.UTIL_ITER_PENDIENTE);

            Add(p.FIRMA_DIGITAL_DOCUMENTO_WF, DocuArchiPermissionsWF.FIRMA_DIGITAL_DOCUMENTO_WF);

            Add(p.DEVOLVER_TAREA_WORKFLOW, DocuArchiPermissionsWF.DEVOLVER_TAREA);
            Add(p.EXPORTA_GABINETE_WORKFLOW, DocuArchiPermissionsWF.EXPORTA_GABINETE);
            Add(p.MASTER_ELIMINA_GABINETE_WORKFLOW, DocuArchiPermissionsWF.MASTER_ELIMINA_GABINETE);

            Add(p.REASIGNA_TAREA_WORKFLOW, DocuArchiPermissionsWF.REASIGNA_TAREA_WORKFLOW);
            Add(p.REASIGNA_TAREA_WORKFLOW_SII, DocuArchiPermissionsWF.REASIGNA_TAREA_WORKFLOW_SII);

            Add(p.COPIA_DOCUMENTO_EXPEDIENTE, DocuArchiPermissionsWF.COPIA_DOCUMENTO_EXPEDIENTE);
            Add(p.WF_ACTUALIZA_INDICE_BATCH_WF, DocuArchiPermissionsWF.ACTUALIZA_INDICE_BATCH);

            Add(p.UTIL_VISOR_EXPRESS, DocuArchiPermissionsWF.UTIL_VISOR_EXPRESS);
            Add(p.UTIL_SAVE_DOCUMENT, DocuArchiPermissionsWF.UTIL_SAVE_DOCUMENT);
            Add(p.UTIL_GESTION_REASING_USER, DocuArchiPermissionsWF.UTIL_GESTION_REASIGN_USER);
            Add(p.UTIL_ASIGNA_TAREA, DocuArchiPermissionsWF.UTIL_ASIGNA_TAREA);

            Add(p.UTIL_VER_WF_RESTAURA_VERSION_DOCUMENTO_GABINETE, DocuArchiPermissionsWF.VER_RESTAURA_VERSION);
            Add(p.UTIL_VER_WF_ELIMINA_VERSION_DOCUMENTO, DocuArchiPermissionsWF.VER_ELIMINA_VERSION);
            Add(p.UTIL_VER_WF_REMPLAZA_VERSION_DOCUMENTO, DocuArchiPermissionsWF.VER_REMPLAZA_VERSION);
            Add(p.UTIL_VER_WF_MASTER_REMPLAZA_VERSION_DOCUMENTO, DocuArchiPermissionsWF.VER_MASTER_REMPLAZA_VERSION);

            Add(p.UTIL_SII_REGISTRO_TAREA_RUTA, DocuArchiPermissionsWF.SII_REGISTRO_TAREA_RUTA);
            Add(p.UTIL_SII_REGISTRO_TAREA_FLUJO, DocuArchiPermissionsWF.SII_REGISTRO_TAREA_FLUJO);
            Add(p.UTIL_SII_GESTION_TAREA_RUE, DocuArchiPermissionsWF.SII_GESTION_TAREA_RUE);
            Add(p.UTIL_SII_GESTION_TAREA_VIRTUAL, DocuArchiPermissionsWF.SII_GESTION_TAREA_VIRTUAL);
            Add(p.UTIL_SII_GETION_TAREA, DocuArchiPermissionsWF.SII_GESTION_TAREA);

            Add(p.UTIL_CONSULTA_FJUJOS_TAREA, DocuArchiPermissionsWF.CONSULTA_FLUJOS_TAREA);
            Add(p.UTIL_SII_MODULO_MIGRACION, DocuArchiPermissionsWF.SII_MODULO_MIGRACION);

            Add(p.UTIL_WF_UPDATE_TIPOLOGIA, DocuArchiPermissionsWF.CAMBIAR_TIPOLOGIA_DOCUMENTAL);

            return claims;
        }
    }

}
