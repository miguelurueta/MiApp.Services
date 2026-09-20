using MiApp.Models.Models.GestorDocumental.Common.Audit;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction
{
    public static class DeleteSourceModuleCatalog
    {
        public const string GdProduccion = AuditModuleCatalog.Produccion;
        public const string Workflow = AuditModuleCatalog.Workflow;
        public const string DaConsultaLibre = AuditModuleCatalog.Docuarchi;
        public const string Produccion = AuditModuleCatalog.Produccion;
        public const string Docuarchi = AuditModuleCatalog.Docuarchi;
        public const string Radicacion = AuditModuleCatalog.Radicacion;

        public static bool TryNormalize(string? sourceModule, out string normalized)
        {
            normalized = string.Empty;
            if (!TryNormalizePublicSource(sourceModule, out var publicSource))
            {
                return false;
            }

            // RADICACION es una fuente funcional pública, no una política de
            // eliminación independiente. Conserva todas las restricciones
            // endurecidas que históricamente se evaluaban como PRODUCCION.
            normalized = string.Equals(publicSource, Radicacion, StringComparison.Ordinal)
                ? Produccion
                : publicSource;
            return true;
        }

        public static bool TryNormalizePublicSource(string? sourceModule, out string normalized)
        {
            normalized = string.Empty;
            if (!AuditModuleCatalog.TryNormalize(sourceModule, out var module))
            {
                return false;
            }

            if (!string.Equals(module, Radicacion, StringComparison.Ordinal) &&
                !AuditModuleCatalog.IsDeleteSourceAllowed(module))
            {
                return false;
            }

            normalized = module;
            return true;
        }
    }
}
