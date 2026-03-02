using MiApp.Models.Models.Workflow.Usuario;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;
using System.Security.Claims;
namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras
{
    public sealed class WorkflowDiagramadorClaimsBuilder
    {
        public IEnumerable<Claim> Build(WfPerfilDiagramador p)
        {
            var claims = new List<Claim>();
            void Add(int flag, string perm) { if (flag == 1) claims.Add(new Claim(DocuArchiClaimTypes.permisos, perm)); }
            Add(p.IMPORTADOR_RUTA, DocuArchiPermissionsWFDiagramador.IMPORTADOR_RUTA);
            Add(p.CREA_FLUJO_TRABAJO, DocuArchiPermissionsWFDiagramador.CREA_FLUJO_TRABAJO);
            Add(p.AGREGA_ACTIVIDAD, DocuArchiPermissionsWFDiagramador.AGREGA_ACTIVIDAD);
            Add(p.CONECTA_ACTIVIDAD, DocuArchiPermissionsWFDiagramador.CONECTA_ACTIVIDAD);
            Add(p.ELIMINA_ACTIVIDAD, DocuArchiPermissionsWFDiagramador.ELIMINA_ACTIVIDAD);
            Add(p.ELIMINA_CONECTOR, DocuArchiPermissionsWFDiagramador.ELIMINA_CONECTOR);
            Add(p.DIAGRAMADOR, DocuArchiPermissionsWFDiagramador.DIAGRAMADOR);
            Add(p.MIGRACION, DocuArchiPermissionsWFDiagramador.MIGRACION);
            return claims;
        }
    }
}
