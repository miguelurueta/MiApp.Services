using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Radicacion.Usuario;
using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.GD;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.RA;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WF;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WFD;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata
{
    public static class PermissionMetadataValidator
    {
        public static void ValidateAll()
        {
            Validate<RemitDestInternoPerfilProduccion>(GestionDocumentalPermissionMetadata.All());
            Validate<PermisosUsuarioWorkflow>(WorkflowPermissionMetadata.All());
            Validate<WfPerfilDiagramador>(WorkflowDiagramadorPermissionMetadata.All());
            Validate<PerfilarUsuarioRadicador>(RadicacionPermissionMetadata.All());
        }

        private static void Validate<T>(IEnumerable<PermissionMetadata> perms)
        {
            foreach (var p in perms)
            {
                if (typeof(T).GetProperty(p.Field) == null)
                    throw new Exception($"Campo {p.Field} no existe ({p.Claim})");
            }
        }
    }

}
