using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSignedVersionsRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteSignedVersionsRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 56;
        public string Code => "DELETE_SIGNED_VERSIONS_BLOCKED";

        public Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            if (_dataProvider.HasMasterSignatureDeletePermission())
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
            }

            if (context.Snapshot.SignedVersionsCount > 1)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "El documento tiene versiones firmadas. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteSignedVersionsRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
