using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Physical
{
    public interface IStorageDeleteCompensationService
    {
        Task<bool> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport report,
            IReadOnlyCollection<string> failedFiles,
            CancellationToken cancellationToken = default);
    }

    public sealed class StorageDeleteCompensationService : IStorageDeleteCompensationService
    {
        private readonly ILogger<StorageDeleteCompensationService> _logger;

        public StorageDeleteCompensationService(ILogger<StorageDeleteCompensationService> logger)
        {
            _logger = logger;
        }

        public Task<bool> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport report,
            IReadOnlyCollection<string> failedFiles,
            CancellationToken cancellationToken = default)
        {
            try
            {
                _logger.LogWarning(
                    "Delete compensation recorded requestId={RequestId} idAlmacen={IdAlmacen} failedCount={FailedCount} failed={FailedFiles}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen,
                    failedFiles?.Count ?? 0,
                    failedFiles == null ? string.Empty : string.Join(",", failedFiles));

                // Compensación operativa en SCRUM-219: registrar inconsistencia post-commit.
                // No se revierten mutaciones DB principales en esta fase.
                return Task.FromResult(true);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete compensation failed requestId={RequestId} idAlmacen={IdAlmacen}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen);
                return Task.FromResult(false);
            }
        }
    }
}
