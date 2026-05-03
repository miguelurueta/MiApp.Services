using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private readonly IStorageValidationPipeline _validationPipeline;
        private readonly IStorageTransactionCoordinator _transactionCoordinator;
        private readonly IStoragePhysicalPhaseExecutor _physicalPhaseExecutor;
        private readonly ILogger<DocumentStorageOrchestrator> _logger;

        public DocumentStorageOrchestrator(
            IStorageValidationPipeline validationPipeline,
            IStorageTransactionCoordinator transactionCoordinator,
            IStoragePhysicalPhaseExecutor physicalPhaseExecutor,
            ILogger<DocumentStorageOrchestrator> logger)
        {
            _validationPipeline = validationPipeline;
            _transactionCoordinator = transactionCoordinator;
            _physicalPhaseExecutor = physicalPhaseExecutor;
            _logger = logger;
        }

        public async Task<AlmacenarDocumentoResult> ExecuteAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                throw new ArgumentException("RequestId requerido", nameof(context));
            }

            _logger.LogInformation("Orchestrator iniciado requestId={RequestId}", context.RequestId);

            var validation = await _validationPipeline.ValidateAsync(context);
            if (!validation.IsValid)
            {
                throw new StorageValidationException(validation.Errors);
            }

            var txResult = await _transactionCoordinator.ExecuteAsync(context);
            var physicalResult = await _physicalPhaseExecutor.ExecuteAsync(context, txResult);

            return new AlmacenarDocumentoResult
            {
                IdAlmacen = txResult.IdentityReservation.Identity.IdAlmacen,
                IdRegistroProduccionDocumental = txResult.IdRegistroProduccionDocumental,
                NombreArchivoFinal = physicalResult.NombreArchivoFinal,
                RequestId = context.RequestId,
                Estado = physicalResult.Estado
            };
        }
    }
}
