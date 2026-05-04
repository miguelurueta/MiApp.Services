using System.IO;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StoragePhysicalPhaseExecutor : IStoragePhysicalPhaseExecutor
    {
        private readonly IStoragePlanBuilder _storagePlanBuilder;
        private readonly IStorageXmlBuilder _storageXmlBuilder;
        private readonly IStorageFileWriter _storageFileWriter;
        private readonly IStorageXmlWriter _storageXmlWriter;
        private readonly IStorageCompensationManager _compensationManager;
        private readonly ILogger<StoragePhysicalPhaseExecutor> _logger;

        public StoragePhysicalPhaseExecutor(
            IStoragePlanBuilder storagePlanBuilder,
            IStorageXmlBuilder storageXmlBuilder,
            IStorageFileWriter storageFileWriter,
            IStorageXmlWriter storageXmlWriter,
            IStorageCompensationManager compensationManager,
            ILogger<StoragePhysicalPhaseExecutor> logger)
        {
            _storagePlanBuilder = storagePlanBuilder;
            _storageXmlBuilder = storageXmlBuilder;
            _storageFileWriter = storageFileWriter;
            _storageXmlWriter = storageXmlWriter;
            _compensationManager = compensationManager;
            _logger = logger;
        }

        public async Task<StoragePhysicalStatusModel> ExecuteAsync(StorageContext context, StorageTransactionResult transactionResult)
        {
            var compensationPlan = new StorageCompensationPlan();

            try
            {
                _logger.LogInformation("inicio fase fisica requestId={RequestId}", context.RequestId);

                var filePlan = await _storagePlanBuilder.BuildFilePlanAsync(context, transactionResult);
                var primaryFile = await _storageFileWriter.CopyAsync(filePlan, compensationPlan, context.RequestId);

                var xmlModel = _storageXmlBuilder.BuildXmlModel(context, transactionResult);
                await _storageXmlWriter.WriteAsync(filePlan, xmlModel, compensationPlan, context.RequestId);

                _logger.LogInformation(
                    "fase fisica completada requestId={RequestId} idAlmacen={IdAlmacen}",
                    context.RequestId,
                    transactionResult.IdentityReservation.Identity.IdAlmacen);

                return new StoragePhysicalStatusModel
                {
                    RequestId = context.RequestId,
                    IdAlmacen = transactionResult.IdentityReservation.Identity.IdAlmacen,
                    NombreArchivoFinal = Path.GetFileName(primaryFile),
                    Estado = StorageDocumentState.Completed,
                    ErrorMessage = null,
                    FechaActualizacion = DateTime.UtcNow
                };
            }
            catch (Exception ex)
            {
                await _compensationManager.ExecuteAsync(compensationPlan, context.RequestId);
                _logger.LogError(ex, "error fase fisica requestId={RequestId}", context.RequestId);

                throw ex as StoragePhysicalException
                      ?? new StoragePhysicalException("Error en fase física (FileSystem/XML)", ex);
            }
        }
    }
}
