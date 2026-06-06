using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSignedDocumentRule : IStorageDeleteRestriction
    {
        private readonly IDeleteOverridePolicy _overridePolicy;

        public DeleteSignedDocumentRule(IDeleteOverridePolicy overridePolicy)
        {
            _overridePolicy = overridePolicy;
        }

        public int Order => 55;
        public string Code => "DELETE_SIGNED_DOCUMENT_BLOCKED";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            if (context.Snapshot.IsSignedDocument)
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
                    "Documento firmado electrónicamente. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteSignedDocumentRule));
            }

            return StorageDeleteRuleResultFactory.Allow();
        }
    }
}
