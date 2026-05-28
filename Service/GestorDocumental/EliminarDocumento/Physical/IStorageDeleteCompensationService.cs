using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Physical
{
    public interface IStorageDeleteCompensationService
    {
        Task<bool> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport report,
            string errorCode,
            IReadOnlyCollection<string> failedFiles,
            CancellationToken cancellationToken = default);
    }

    public sealed class StorageDeleteCompensationService : IStorageDeleteCompensationService
    {
        private readonly IStorageDeleteCompensationRepository _repository;
        private readonly ILogger<StorageDeleteCompensationService> _logger;

        public StorageDeleteCompensationService(
            IStorageDeleteCompensationRepository repository,
            ILogger<StorageDeleteCompensationService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<bool> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport report,
            string errorCode,
            IReadOnlyCollection<string> failedFiles,
            CancellationToken cancellationToken = default)
        {
            try
            {
                if (context == null || report == null || string.IsNullOrWhiteSpace(errorCode))
                {
                    return false;
                }

                if (string.IsNullOrWhiteSpace(context.DefaultDbAlias))
                {
                    return false;
                }

                var evidence = new StorageDeleteCompensationEvidence
                {
                    RequestId = report.RequestId,
                    IdAlmacen = report.IdAlmacen,
                    NombreGabinete = report.NombreGabinete,
                    SourceModule = context.SourceModule,
                    ErrorCode = errorCode,
                    FailedFiles = failedFiles ?? Array.Empty<string>(),
                    IdRegistroProduccionDocumental = report.ProduccionRecordId > 0
                        ? report.ProduccionRecordId
                        : null,
                    TimestampUtc = DateTime.UtcNow
                };

                var persisted = await _repository.WriteEvidenceAsync(evidence, context.DefaultDbAlias);

                _logger.LogWarning(
                    "Delete compensation recorded requestId={RequestId} idAlmacen={IdAlmacen} sourceModule={SourceModule} errorCode={ErrorCode} persisted={Persisted} failedCount={FailedCount} failed={FailedFiles}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen,
                    context?.SourceModule,
                    errorCode,
                    persisted,
                    failedFiles?.Count ?? 0,
                    failedFiles == null ? string.Empty : string.Join(",", failedFiles));

                return persisted;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete compensation failed requestId={RequestId} idAlmacen={IdAlmacen}",
                    report?.RequestId ?? context?.RequestId,
                    report?.IdAlmacen ?? context?.IdAlmacen);
                return false;
            }
        }
    }
}
