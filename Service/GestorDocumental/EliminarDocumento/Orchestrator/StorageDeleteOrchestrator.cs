using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Transaction;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Orchestrator
{
    public sealed class StorageDeleteOrchestrator : IStorageDeleteOrchestrator
    {
        private readonly IStorageDeleteTransactionCoordinator _transactionCoordinator;
        private readonly ILogger<StorageDeleteOrchestrator> _logger;

        public StorageDeleteOrchestrator(
            IStorageDeleteTransactionCoordinator transactionCoordinator,
            ILogger<StorageDeleteOrchestrator> logger)
        {
            _transactionCoordinator = transactionCoordinator;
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

            var result = await _transactionCoordinator.ExecuteAsync(context, cancellationToken);

            _logger.LogInformation(
                "Delete orchestrator DB phase end requestId={RequestId} idAlmacen={IdAlmacen} success={Success} code={Code}",
                context?.RequestId,
                context?.IdAlmacen,
                result.Success,
                result.Code);

            return result;
        }
    }
}
