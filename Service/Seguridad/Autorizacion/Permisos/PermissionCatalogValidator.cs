using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Permisos
{
    public static class PermissionCatalogValidator
    {
        /// <summary>
        /// Valida todos los claims emitidos vs todo el catálogo de metadata
        /// </summary>
        public static (List<string> missingInMetadata, List<string> extraInMetadata)
            Validate(IEnumerable<string> emittedClaims, IEnumerable<PermissionMetadata> metadata)
        {
            var emitted = new HashSet<string>(
                emittedClaims.Select(PermissionClaimNormalizer.Normalize)
            );

            var meta = new HashSet<string>(
                metadata.Select(m => PermissionClaimNormalizer.Normalize(m.Claim))
            );

            var missing = emitted.Where(c => !meta.Contains(c)).OrderBy(x => x).ToList();
            var extra = meta.Where(c => !emitted.Contains(c)).OrderBy(x => x).ToList();

            return (missing, extra);
        }


        public static (List<string> missing, List<string> removed)
  ValidateByModule(
      IEnumerable<string> emittedClaims,
      IEnumerable<PermissionMetadata> metadata,
      string modulo
  )
        {
            IEnumerable<string> emitted;

            if (modulo == "WF")
            {
                emitted = emittedClaims
                    .Where(c =>
                        c.StartsWith("wf.") &&
                        !c.StartsWith("wf.diagram.") &&
                        c != "wf.diagramador"
                    );
            }
            else if (modulo == "WFD")
            {
                emitted = emittedClaims
                    .Where(c =>
                        c.StartsWith("wf.diagram.") ||
                        c == "wf.diagramador"
                    );
            }
            else
            {
                emitted = emittedClaims
                    .Where(c => c.StartsWith($"{modulo.ToLower()}."));
            }

            // 🔹 Normalización
            var emittedNorm = new HashSet<string>(
                emitted.Select(PermissionClaimNormalizer.Normalize)
            );

            var metaNorm = new HashSet<string>(
                metadata
                    .Where(m => m.Modulo == modulo)
                    .Select(m => PermissionClaimNormalizer.Normalize(m.Claim))
            );

            // ❌ ERROR REAL: claim emitido sin metadata
            var missing = emittedNorm
                .Where(c => !metaNorm.Contains(c))
                .OrderBy(x => x)
                .ToList();

            // ⚠️ INFO: permiso definido pero el usuario NO lo tiene
            var removed = metaNorm
                .Where(c => !emittedNorm.Contains(c))
                .OrderBy(x => x)
                .ToList();

            return (missing, removed);
        }



    }
}
