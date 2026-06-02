using System;
using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteSharedDocumentRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteSharedDocumentRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 25;
        public string Code => "DEL-BIZ-SHARED-ACTIVE";

        public async Task<StorageDeleteRestrictionResult> EvaluateAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context?.Snapshot == null)
            {
                return StorageDeleteRuleResultFactory.Allow();
            }

            try
            {
                var sharedState = await _dataProvider.ResolveSharedDocumentStateAsync(
                    context.IdAlmacen,
                    context.Snapshot.NombreGabinete,
                    context.DefaultDbAlias,
                    cancellationToken);

                context.Snapshot = MergeSharedState(context.Snapshot, sharedState);

                if (context.Snapshot.HasSharedDocumentRelation && context.Snapshot.IsSharedDocumentRecordActive)
                {
                    return StorageDeleteRuleResultFactory.Block(
                        Code,
                        "El documento tiene relaciones compartidas activas",
                        Order,
                        "shared",
                        nameof(DeleteSharedDocumentRule));
                }

                return StorageDeleteRuleResultFactory.Allow();
            }
            catch (Exception)
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No fue posible validar relación de documento compartido",
                    Order,
                    "idAlmacen",
                    nameof(DeleteSharedDocumentRule));
            }
        }

        private static StorageDeleteSnapshot MergeSharedState(
            StorageDeleteSnapshot snapshot,
            StorageSharedDocumentRestrictionState sharedState)
        {
            return new StorageDeleteSnapshot
            {
                IdAlmacen = snapshot.IdAlmacen,
                NombreGabinete = snapshot.NombreGabinete,
                Disco = snapshot.Disco,
                Carpeta = snapshot.Carpeta,
                Paginas = snapshot.Paginas,
                TipoDocumentoEstado = snapshot.TipoDocumentoEstado,
                UsuarioPropietario = snapshot.UsuarioPropietario,
                IdTareaWorkflow = snapshot.IdTareaWorkflow,
                IdRutaWorkflow = snapshot.IdRutaWorkflow,
                HasExpedienteLink = snapshot.HasExpedienteLink,
                IsExpedienteClosed = snapshot.IsExpedienteClosed,
                SignedVersionsCount = snapshot.SignedVersionsCount,
                IsSignedDocument = snapshot.IsSignedDocument,
                LastOperation = snapshot.LastOperation,
                HasSharedDocumentRelation = sharedState.HasRelation,
                SharedDocumentRecordId = sharedState.SharedRecordId,
                IsSharedDocumentRecordActive = sharedState.IsActiveSharedRecord,
                HasProduccionRecord = snapshot.HasProduccionRecord,
                ProduccionRecordId = snapshot.ProduccionRecordId,
                HasRadicadoRelacion = snapshot.HasRadicadoRelacion,
                RadicadoRelacionado = snapshot.RadicadoRelacionado,
                WorkflowRelationState = snapshot.WorkflowRelationState,
                WorkflowReplacementUpdate = snapshot.WorkflowReplacementUpdate
            };
        }
    }
}
