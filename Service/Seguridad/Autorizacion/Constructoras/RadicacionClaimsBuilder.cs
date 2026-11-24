using MiApp.Models.Models.Radicacion.Usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras
{
    public sealed class RadicacionClaimsBuilder
    {
        /// <summary>Construye los permisos del perfil RADICACION; solo el flag 1 concede la capacidad de su módulo.</summary>
        /// <param name="p">Perfil leído por servidor al iniciar o renovar la sesión del módulo.</param>
        /// <returns>Claims independientes, conservando los permisos históricos y Migración.</returns>
        public IEnumerable<Claim> Build(PerfilarUsuarioRadicador p)
        {
            var claims = new List<Claim>();
            void Add(int flag, string perm) { if (flag == 1) claims.Add(new Claim(DocuArchiClaimTypes.permisos, perm)); }

            Add(p.Permiso_Radicado, DocuArchiPermissionsRA.RADICAR);
            Add(p.Permiso_Adicionar_Dest_Interno, DocuArchiPermissionsRA.ADICIONAR_DEST_INTERNO);
            Add(p.Permiso_Consulta, DocuArchiPermissionsRA.CONSULTAR);
            Add(p.Permiso_Eidta_Radicado, DocuArchiPermissionsRA.EDITAR_RADICADO);
            Add(p.Permiso_Elimina_Radicado, DocuArchiPermissionsRA.ELIMINAR_RADICADO);

            Add(p.Permiso_Generar_Guia, DocuArchiPermissionsRA.GENERAR_GUIA);
            Add(p.Permiso_Imprimir_Guia, DocuArchiPermissionsRA.IMPRIMIR_GUIA);
            Add(p.Permiso_Eliminar_Guia, DocuArchiPermissionsRA.ELIMINAR_GUIA);
            Add(p.Permiso_Editar_Guia, DocuArchiPermissionsRA.EDITAR_GUIA);

            Add(p.Permiso_Gestion_Respuesta, DocuArchiPermissionsRA.GESTION_RESPUESTA);
            Add(p.Permiso_Gestion_Correspondencia, DocuArchiPermissionsRA.GESTION_CORRESPONDENCIA);
            Add(p.Permiso_Gestion_Reportes, DocuArchiPermissionsRA.GESTION_REPORTES);

            Add(p.Permiso_remision_correspondencia_interna, DocuArchiPermissionsRA.REMISION_CORRESPONDENCIA_INTERNA);
            Add(p.Permiso_Gestion_Correspondencia_Simple, DocuArchiPermissionsRA.GESTION_CORRESPONDENCIA_SIMPLE);

            Add(p.PermisoHistorialCorrespodencia, DocuArchiPermissionsRA.HISTORIAL_CORRESPONDENCIA);
            Add(p.PermisoCorrespodenciaArchiva, DocuArchiPermissionsRA.CORRESPONDENCIA_ARCHIVA);
            Add(p.PermisoCorrespodenciaReversa, DocuArchiPermissionsRA.CORRESPONDENCIA_REVERSA);
            Add(p.PermisoCorrespodenciaReasignar, DocuArchiPermissionsRA.CORRESPONDENCIA_REASIGNAR);

            Add(p.PermisoControlCorrespodenciaReversa, DocuArchiPermissionsRA.CONTROL_REVERSA);
            Add(p.PermisoControlCorrespodenciaReasigna, DocuArchiPermissionsRA.CONTROL_REASIGNA);
            Add(p.PermisoControlCorrespodencia, DocuArchiPermissionsRA.CONTROL_CORRESP);
            Add(p.PermisoControlCorrespodenciaArchiva, DocuArchiPermissionsRA.CONTROL_ARCHIVA);

            Add(p.PermisoRadicacionInterna, DocuArchiPermissionsRA.RADICACION_INTERNA);
            Add(p.PermisoRadicacionInternaAnombreTercero, DocuArchiPermissionsRA.RADICACION_INTERNA_NOMBRE_TERCERO);
            Add(p.PermisoRadicacionInternaAddTercero, DocuArchiPermissionsRA.RADICACION_INTERNA_ADD_TERCERO);
            Add(p.PermisoRadicacionInternaEDTercero, DocuArchiPermissionsRA.RADICACION_INTERNA_EDIT_TERCERO);
            Add(p.PermisoRadicacionInternaDelTercero, DocuArchiPermissionsRA.RADICACION_INTERNA_DEL_TERCERO);
            Add(p.PermisoRadicacionInternaEditaRadicado, DocuArchiPermissionsRA.RADICACION_INTERNA_EDITA_RADICADO);
            Add(p.PermisoRadicacionInternaEditaRsdicadoTipoTramite, DocuArchiPermissionsRA.RADICACION_INTERNA_EDITA_TIPO_TRAMITE);
            Add(p.PermisoRadicacionInternaEditaDocumetoRadicado, DocuArchiPermissionsRA.RADICACION_INTERNA_EDITA_DOC);
            Add(p.PermisoRadicacionInternaConsulta, DocuArchiPermissionsRA.RADICACION_INTERNA_CONSULTA);

            Add(p.RaPermisoIprimeRadicado, DocuArchiPermissionsRA.IMPRIME_RADICADO);

            Add(p.UTIL_RA_UPDATE_TIPOLOGIA, DocuArchiPermissionsRA.CAMBIAR_TIPOLOGIA_DOCUMENTAL);

            return claims;
        }
    }
}
