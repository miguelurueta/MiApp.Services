using System;
using System.Threading;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Rules
{
    public sealed class DeleteProductionRadicadoRule : IStorageDeleteRestriction
    {
        private readonly IStorageDeleteRestrictionDataProvider _dataProvider;

        public DeleteProductionRadicadoRule(IStorageDeleteRestrictionDataProvider dataProvider)
        {
            _dataProvider = dataProvider;
        }

        public int Order => 27;
        public string Code => "DELETE_PRODUCCION_RADICADO_RELATED";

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
                var state = await _dataProvider.ResolveProductionRadicadoStateAsync(
                    context.IdAlmacen,
                    context.Snapshot.NombreGabinete,
                    context.DefaultDbAlias,
                    cancellationToken);

                context.Snapshot = MergeProductionRadicadoState(context.Snapshot, state);
                return StorageDeleteRuleResultFactory.Allow();
            }
            catch (Exception)
            {
                return StorageDeleteRuleResultFactory.Block(
                    Code,
                    "No fue posible validar relación producción/radicado del documento",
                    Order,
                    "idAlmacen",
                    nameof(DeleteProductionRadicadoRule));
            }
        }

        private static StorageDeleteSnapshot MergeProductionRadicadoState(
            StorageDeleteSnapshot snapshot,
            StorageProductionRadicadoRestrictionState state)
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
                HasSharedDocumentRelation = snapshot.HasSharedDocumentRelation,
                SharedDocumentRecordId = snapshot.SharedDocumentRecordId,
                IsSharedDocumentRecordActive = snapshot.IsSharedDocumentRecordActive,
                HasProduccionRecord = state.HasProduccionRecord,
                ProduccionRecordId = state.ProduccionRecordId,
                HasRadicadoRelacion = state.HasRadicadoRelacion,
                RadicadoRelacionado = state.RadicadoRelacionado
            };
        }
    }
}
