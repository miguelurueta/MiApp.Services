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

        public static bool TryNormalize(string? sourceModule, out string normalized)
        {
            return AuditModuleCatalog.TryNormalizeDeleteSource(sourceModule, out normalized);
        }
    }
}
