using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Physical;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Transaction;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Orchestrator
{
    public sealed class StorageDeleteOrchestrator : IStorageDeleteOrchestrator
    {
        private readonly IStorageDeleteTransactionCoordinator _transactionCoordinator;
        private readonly IStorageDeletePhysicalExecutor _physicalExecutor;
        private readonly ILogger<StorageDeleteOrchestrator> _logger;

        public StorageDeleteOrchestrator(
            IStorageDeleteTransactionCoordinator transactionCoordinator,
            IStorageDeletePhysicalExecutor physicalExecutor,
            ILogger<StorageDeleteOrchestrator> logger)
        {
            _transactionCoordinator = transactionCoordinator;
            _physicalExecutor = physicalExecutor;
            _logger = logger;
        }

        public async Task<StorageDeleteTransactionResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            _logger.LogInformation(
                "Delete orchestrator DB phase start requestId={RequestId} idAlmacen={IdAlmacen} gabinete={Gabinete}",
                context?.RequestId,
                context?.IdAlmacen,
                context?.NombreGabinete);

            var transactionResult = await _transactionCoordinator.ExecuteAsync(context, cancellationToken);

            _logger.LogInformation(
                "Delete orchestrator DB phase end requestId={RequestId} idAlmacen={IdAlmacen} success={Success} code={Code}",
                context?.RequestId,
                context?.IdAlmacen,
                transactionResult.Success,
                transactionResult.Code);

            if (!transactionResult.Success || transactionResult.MutationReport == null)
            {
                return transactionResult;
            }

            _logger.LogInformation(
                "Delete orchestrator physical phase start requestId={RequestId} idAlmacen={IdAlmacen}",
                context?.RequestId,
                context?.IdAlmacen);

            var physicalResult = await _physicalExecutor.ExecuteAsync(
                context,
                transactionResult.MutationReport,
                cancellationToken);

            _logger.LogInformation(
                "Delete orchestrator physical phase end requestId={RequestId} idAlmacen={IdAlmacen} success={Success} code={Code}",
                context?.RequestId,
                context?.IdAlmacen,
                physicalResult.Success,
                physicalResult.Code);

            if (!physicalResult.Success)
            {
                return StorageDeleteTransactionResult.Fail(
                    physicalResult.Code,
                    physicalResult.Message,
                    transactionResult.MutationReport,
                    physicalResult);
            }

            return StorageDeleteTransactionResult.Ok(
                transactionResult.MutationReport,
                "DELETE_OK",
                "Documento eliminado (DB + FS)",
                physicalResult);
        }
    }
}
