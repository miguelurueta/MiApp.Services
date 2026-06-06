using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSignedVersionsRule : IStorageDeleteRestriction
    {
        private readonly IDeleteOverridePolicy _overridePolicy;

        public DeleteSignedVersionsRule(IDeleteOverridePolicy overridePolicy)
        {
            _overridePolicy = overridePolicy;
        }

        public int Order => 56;
        public string Code => "DELETE_SIGNED_VERSIONS_BLOCKED";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            if (context.Snapshot.SignedVersionsCount > 1)
            {
                var overrideDecision = await _overridePolicy.CanOverrideAsync(
                    Code,
                    context,
                    cancellationToken);

                if (overrideDecision.Allowed)
                {
                    return StorageDeleteRuleResultFactory.Allow();
                }

                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "El documento tiene versiones firmadas. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteSignedVersionsRule));
            }

            return StorageDeleteRuleResultFactory.Allow();
        }
    }
}
