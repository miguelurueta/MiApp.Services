
namespace MiApp.Services.Service.Seguridad.Autorizacion.Permisos
{
    public static class PermissionClaimNormalizer
    {
        // Canonical = el que sale en JWT hoy (lo que estás mostrando en /TestPermisosUsuario)
        private static readonly Dictionary<string, string> _aliases = new(StringComparer.OrdinalIgnoreCase)
        {
            // GD typos / variantes históricas
            ["gd.doc.radicarenviar"] = "gd.doc.radicar.enviar",
            ["gd.doc.radicarenviar.documento"] = "gd.doc.radicar.enviar",

            ["gd.uc.aplicatrd"] = "gd.uc.trd.aplicar",
            ["gd.uc.transladar"] = "gd.uc.trasladar",

            ["gd.expediente.registrar"] = "gd.exp.registrar",
            ["gd.expediente.editar"] = "gd.exp.editar",
            ["gd.expediente.eliminar"] = "gd.exp.eliminar",
            ["gd.expediente.archivar"] = "gd.exp.archivar",
            ["gd.expediente.aplicatrd"] = "gd.exp.trd.aplicar",
            ["gd.expediente.transladar"] = "gd.exp.trasladar",

            // Si en algún punto tu metadata usó esto:
            ["gd.correspondencia.archivar"] = "gd.cor.archiva.tramite",
        };

        public static string Normalize(string claim)
        {
            if (string.IsNullOrWhiteSpace(claim)) return claim;

            claim = claim.Trim();

            // normalización básica
            while (claim.Contains("..")) claim = claim.Replace("..", ".");
            claim = claim.ToLowerInvariant();

            return _aliases.TryGetValue(claim, out var canonical) ? canonical : claim;
        }
    }
}
