using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Physical
{
    public interface IStorageDeleteAuditService
    {
        Task WriteAsync(
            StorageDeleteRestrictionContext? context,
            StorageDeleteMutationReport? report,
            StorageDeletePhysicalResult result,
            CancellationToken cancellationToken = default);
    }

    public sealed class StorageDeleteAuditService : IStorageDeleteAuditService
    {
        private readonly ILogger<StorageDeleteAuditService> _logger;

        public StorageDeleteAuditService(ILogger<StorageDeleteAuditService> logger)
        {
            _logger = logger;
        }

        public Task WriteAsync(
            StorageDeleteRestrictionContext? context,
            StorageDeleteMutationReport? report,
            StorageDeletePhysicalResult result,
            CancellationToken cancellationToken = default)
        {
            if (result.Success)
            {
                _logger.LogInformation(
                    "Delete physical audit success requestId={RequestId} idAlmacen={IdAlmacen} deletedCount={DeletedCount} missingCount={MissingCount} xmlIndexReconciliationMarked={XmlIndexReconciliationMarked}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen,
                    result.DeletedFiles.Count,
                    result.MissingFiles.Count,
                    result.XmlIndexReconciliationMarked);
            }
            else
            {
                _logger.LogWarning(
                    "Delete physical audit fail requestId={RequestId} idAlmacen={IdAlmacen} code={Code} failedCount={FailedCount} compensationExecuted={CompensationExecuted} xmlIndexReconciliationMarked={XmlIndexReconciliationMarked}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen,
                    result.Code,
                    result.FailedFiles.Count,
                    result.CompensationExecuted,
                    result.XmlIndexReconciliationMarked);
            }

            return Task.CompletedTask;
        }
    }
}
