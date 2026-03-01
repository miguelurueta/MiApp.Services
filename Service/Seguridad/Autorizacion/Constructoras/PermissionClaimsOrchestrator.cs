using MiApp.Models.Models.GestorDocumental.usuario;
using MiApp.Models.Models.Radicacion.Usuario;
using MiApp.Models.Models.Workflow.Usuario;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras
{
    public sealed class PermissionClaimsOrchestrator
    {
        private readonly GestionDocumentalClaimsBuilder _gd;
        private readonly WorkflowClaimsBuilder _wf;
        private readonly WorkflowDiagramadorClaimsBuilder _wfd;
        private readonly RadicacionClaimsBuilder _ra;

        public PermissionClaimsOrchestrator(
            GestionDocumentalClaimsBuilder gd,
            WorkflowClaimsBuilder wf,
            WorkflowDiagramadorClaimsBuilder wfd,
            RadicacionClaimsBuilder ra)
        {
            _gd = gd; _wf = wf; _wfd = wfd; _ra = ra;
        }

        public IReadOnlyCollection<Claim> Build(
            RemitDestInternoPerfilProduccion? gd,
            PermisosUsuarioWorkflow? wf,
            WfPerfilDiagramador? wfd,
            PerfilarUsuarioRadicador? ra)
        {
            var claims = new List<Claim>();

            if (gd != null) claims.AddRange(_gd.Build(gd));
            if (wf != null) claims.AddRange(_wf.Build(wf));
            if (wfd != null) claims.AddRange(_wfd.Build(wfd));
            if (ra != null) claims.AddRange(_ra.Build(ra));

            // elimina duplicados de perm
            return claims
                .GroupBy(c => $"{c.Type}:{c.Value}", StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }
    }

}
