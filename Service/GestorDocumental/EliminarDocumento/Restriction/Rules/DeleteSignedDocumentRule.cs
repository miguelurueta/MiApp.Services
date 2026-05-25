using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSignedDocumentRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteSignedDocumentRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 55;
        public string Code => "DELETE_SIGNED_DOCUMENT_BLOCKED";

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

            if (context.Snapshot.IsSignedDocument)
            {
                return Task.FromResult(StorageDeleteRuleResultFactory.Block(
                    Code,
                    "Documento firmado electrónicamente. Eliminación bloqueada.",
                    Order,
                    "idAlmacen",
                    nameof(DeleteSignedDocumentRule)));
            }

            return Task.FromResult(StorageDeleteRuleResultFactory.Allow());
        }
    }
}
