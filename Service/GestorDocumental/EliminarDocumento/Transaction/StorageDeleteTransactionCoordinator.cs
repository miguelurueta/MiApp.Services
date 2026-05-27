using System;
using System.Collections.Generic;
using System.Data;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Transaction
{
    public sealed class StorageDeleteTransactionCoordinator : IStorageDeleteTransactionCoordinator
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageDeleteWriteRepository _writeRepository;
        private readonly ILogger<StorageDeleteTransactionCoordinator> _logger;

        public StorageDeleteTransactionCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageDeleteWriteRepository writeRepository,
            ILogger<StorageDeleteTransactionCoordinator> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _writeRepository = writeRepository;
            _logger = logger;
        }

        public async Task<StorageDeleteTransactionResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            CancellationToken cancellationToken = default)
        {
            if (context == null)
            {
                return StorageDeleteTransactionResult.Fail(
                    "DELETE_DB_INCONSISTENT_STATE",
                    "Context de eliminación requerido");
            }

            if (context.Snapshot == null)
            {
                return StorageDeleteTransactionResult.Fail(
                    "DELETE_DB_INCONSISTENT_STATE",
                    "Snapshot requerido para fase transaccional DB");
            }

            if (context.IdAlmacen <= 0 || context.UsuarioId <= 0 || string.IsNullOrWhiteSpace(context.DefaultDbAlias))
            {
                return StorageDeleteTransactionResult.Fail(
                    "DELETE_DB_INCONSISTENT_STATE",
                    "Context de eliminación inválido para fase DB");
            }

            IDbConnection? connection = null;
            IDbTransaction? transaction = null;
            var requestId = context.RequestId;
            var snapshot = context.Snapshot;

            try
            {
                connection = await _dbConnectionFactory.GetOpenConnectionAsync(context.DefaultDbAlias);
                if (connection.State != ConnectionState.Open)
                {
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_LOCK_FAILED",
                        "No fue posible abrir conexión para transacción DB");
                }

                transaction = connection.BeginTransaction(IsolationLevel.Serializable);
                _logger.LogInformation(
                    "Delete DB transaction started requestId={RequestId} idAlmacen={IdAlmacen} gabinete={Gabinete}",
                    requestId,
                    context.IdAlmacen,
                    snapshot.NombreGabinete);

                var lockedDocument = await _writeRepository.LockDocumentAsync(snapshot, connection, transaction);
                if (lockedDocument == null)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_ALREADY_REMOVED",
                        "No existe fila lockeable del documento; pudo ser eliminado previamente");
                }

                var lockedDisk = await _writeRepository.LockDiskAsync(
                    snapshot.NombreGabinete,
                    lockedDocument.Disco,
                    connection,
                    transaction);

                if (lockedDisk == null)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_LOCK_FAILED",
                        "No fue posible lockear disco_detalle");
                }

                var paginasLiberadas = lockedDocument.Paginas > 0
                    ? lockedDocument.Paginas
                    : Math.Max(1, snapshot.Paginas);

                var nuevoNumeroImagenes = lockedDisk.NumeroImagenes - paginasLiberadas;
                if (nuevoNumeroImagenes < 0)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_INCONSISTENT_STATE",
                        "NUMERO_IMAGENES no puede quedar negativo");
                }

                var deleteRows = await _writeRepository.DeleteDocumentAsync(
                    snapshot.NombreGabinete,
                    snapshot.IdAlmacen,
                    connection,
                    transaction);

                if (deleteRows != 1)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_CONCURRENCY_CONFLICT",
                        "No se eliminó exactamente una fila del gabinete");
                }

                var diskUpdateRows = await _writeRepository.UpdateDiskUsageAsync(
                    snapshot.NombreGabinete,
                    lockedDocument.Disco,
                    nuevoNumeroImagenes,
                    connection,
                    transaction);

                if (diskUpdateRows != 1)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_CONCURRENCY_CONFLICT",
                        "No se actualizó exactamente una fila de disco_detalle");
                }

                var logRows = await _writeRepository.InsertDeleteLogAsync(
                    snapshot,
                    context,
                    lockedDocument,
                    connection,
                    transaction);

                if (logRows != 1)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_MUTATION_FAILED",
                        "No se pudo insertar auditoría en logdocuarchi");
                }

                transaction.Commit();

                _logger.LogInformation(
                    "Delete DB transaction committed requestId={RequestId} idAlmacen={IdAlmacen} gabinete={Gabinete}",
                    requestId,
                    snapshot.IdAlmacen,
                    snapshot.NombreGabinete);

                return StorageDeleteTransactionResult.Ok(new StorageDeleteMutationReport
                {
                    RequestId = requestId,
                    IdAlmacen = snapshot.IdAlmacen,
                    NombreGabinete = snapshot.NombreGabinete,
                    Disco = lockedDocument.Disco,
                    PaginasLiberadas = paginasLiberadas,
                    ProduccionRecordId = snapshot.ProduccionRecordId,
                    SharedDocumentRecordId = snapshot.SharedDocumentRecordId,
                    DbCommitSuccess = true,
                    ReadyForPhysicalPhase = true,
                    RowsAffected = new Dictionary<string, int>
                    {
                        ["lock_document"] = 1,
                        ["lock_disk"] = 1,
                        ["delete_document"] = deleteRows,
                        ["update_disk"] = diskUpdateRows,
                        ["insert_log"] = logRows
                    }
                });
            }
            catch (Exception ex)
            {
                if (!TryRollback(transaction, requestId))
                {
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_ROLLBACK_FAILED",
                        "Fallo transaccional y rollback no completado");
                }

                _logger.LogError(
                    ex,
                    "Delete DB transaction failed requestId={RequestId} idAlmacen={IdAlmacen} gabinete={Gabinete}",
                    requestId,
                    context.IdAlmacen,
                    snapshot.NombreGabinete);

                return StorageDeleteTransactionResult.Fail(
                    "DELETE_DB_MUTATION_FAILED",
                    "Error ejecutando mutaciones transaccionales DB");
            }
            finally
            {
                transaction?.Dispose();
                connection?.Dispose();
            }
        }

        private bool TryRollback(IDbTransaction? transaction, string requestId)
        {
            if (transaction == null)
            {
                return true;
            }

            try
            {
                transaction.Rollback();
                return true;
            }
            catch (Exception rollbackEx)
            {
                _logger.LogError(
                    rollbackEx,
                    "Delete DB rollback failed requestId={RequestId}",
                    requestId);
                return false;
            }
        }
    }
}
