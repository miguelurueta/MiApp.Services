using System;
using System.Collections.Generic;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction
{
    public static class DeleteSourceModuleCatalog
    {
        public const string GdProduccion = "GD_PRODUCCION";
        public const string Workflow = "WORKFLOW";
        public const string DaConsultaLibre = "DA_CONSULTA_LIBRE";

        private static readonly HashSet<string> AllowedModules =
            new(StringComparer.OrdinalIgnoreCase)
            {
                GdProduccion,
                Workflow,
                DaConsultaLibre
            };

        public static bool TryNormalize(string? sourceModule, out string normalized)
        {
            normalized = string.Empty;
            if (string.IsNullOrWhiteSpace(sourceModule))
            {
                return false;
            }

            var candidate = sourceModule.Trim().ToUpperInvariant();
            if (!AllowedModules.Contains(candidate))
            {
                return false;
            }

            normalized = candidate;
            return true;
        }
    }
}
