using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private readonly ILogger<DocumentStorageOrchestrator> _logger;
        private readonly IStorageValidationPipeline _validationPipeline;
        private readonly IStorageDocumentMetadataAnalyzer _metadataAnalyzer;
        private readonly IStoragePathResolver _pathResolver;
        private readonly IStorageTransactionCoordinator _transactionCoordinator;
        private readonly IStoragePhysicalPhaseExecutor _physicalPhaseExecutor;

        public DocumentStorageOrchestrator(
            ILogger<DocumentStorageOrchestrator> logger,
            IStorageValidationPipeline validationPipeline,
            IStorageDocumentMetadataAnalyzer metadataAnalyzer,
            IStoragePathResolver pathResolver,
            IStorageTransactionCoordinator transactionCoordinator,
            IStoragePhysicalPhaseExecutor physicalPhaseExecutor)
        {
            _logger = logger;
            _validationPipeline = validationPipeline;
            _metadataAnalyzer = metadataAnalyzer;
            _pathResolver = pathResolver;
            _transactionCoordinator = transactionCoordinator;
            _physicalPhaseExecutor = physicalPhaseExecutor;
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

            try
            {
                _logger.LogInformation(
                    "Orchestrator iniciado requestId={RequestId} nombreGabinete={NombreGabinete} usuarioId={UsuarioId}",
                    context.RequestId,
                    context.NombreGabinete,
                    context.UsuarioId);

                var validationResult = await _validationPipeline.ValidateAsync(context);
                if (!validationResult.IsValid)
                {
                    _logger.LogWarning(
                        "Orchestrator detenido por validaciones requestId={RequestId} cantidadErrores={CantidadErrores}",
                        context.RequestId,
                        validationResult.Errors.Count);
                    throw new StorageValidationException(validationResult.Errors);
                }

                if (context.Command == null || context.Command.Documentos == null || context.Command.Documentos.Count == 0)
                {
                    throw new StorageValidationException(
                    [
                        new StorageError
                        {
                            Code = "DOC_REQUIRED",
                            Message = "Debe existir al menos un documento"
                        }
                    ]);
                }

                var archivosOrigen = context.Command.Documentos
                    .Select(d => _pathResolver.GetTemporaryFilePath(context.RutaTemporalId, d.ArchivoTemporalId))
                    .ToList();

                context.PhysicalMetadata = await _metadataAnalyzer.AnalyzeAsync(context, archivosOrigen);
                if (context.PhysicalMetadata == null || context.PhysicalMetadata.NumeroPaginas <= 0)
                {
                    throw new StoragePhysicalException("No fue posible determinar metadata física del documento");
                }

                var transactionResult = await _transactionCoordinator.ExecuteAsync(context);
                if (!transactionResult.Success || transactionResult.IdentityReservation.Identity.IdAlmacen <= 0)
                {
                    throw new StorageTransactionException("No fue posible reservar identidad de almacenamiento");
                }

                var physicalStatus = await _physicalPhaseExecutor.ExecuteAsync(context, transactionResult);
                if (physicalStatus.Estado != StorageDocumentState.Completed || physicalStatus.IdAlmacen <= 0)
                {
                    throw new StoragePhysicalException("La fase física no finalizó correctamente");
                }

                _logger.LogInformation(
                    "Orchestrator completado requestId={RequestId} idAlmacen={IdAlmacen} estado={Estado}",
                    context.RequestId,
                    physicalStatus.IdAlmacen,
                    physicalStatus.Estado);

                return new AlmacenarDocumentoResult
                {
                    IdAlmacen = physicalStatus.IdAlmacen,
                    IdRegistroProduccionDocumental = transactionResult.IdRegistroProduccionDocumental,
                    NombreArchivoFinal = physicalStatus.NombreArchivoFinal,
                    RequestId = context.RequestId,
                    Estado = physicalStatus.Estado
                };
            }
            catch (StorageException ex)
            {
                _logger.LogError(
                    ex,
                    "Orchestrator fallo controlado requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.NombreGabinete);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Orchestrator fallo no controlado requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.NombreGabinete);
                throw new StorageTransactionException("Error general en la orquestación de almacenamiento", ex);
            }
        }
    }
}
