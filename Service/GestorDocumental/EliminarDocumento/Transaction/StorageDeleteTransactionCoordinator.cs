using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Repository.Repositorio.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Transaction
{
    public sealed class StorageDeleteTransactionCoordinator : IStorageDeleteTransactionCoordinator
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageDeleteWriteRepository _writeRepository;
        private readonly IWorkflowDeleteRelationRepository _workflowRelationRepository;
        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly ILogger<StorageDeleteTransactionCoordinator> _logger;

        public StorageDeleteTransactionCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageDeleteWriteRepository writeRepository,
            IWorkflowDeleteRelationRepository workflowRelationRepository,
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            ILogger<StorageDeleteTransactionCoordinator> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _writeRepository = writeRepository;
            _workflowRelationRepository = workflowRelationRepository;
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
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
            IDbConnection? workflowConnection = null;
            IDbTransaction? workflowTransaction = null;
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
                var nuevoNumPagCarp = lockedDisk.NumPagCarp - paginasLiberadas;
                if (nuevoNumeroImagenes < 0)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_INCONSISTENT_STATE",
                        "NUMERO_IMAGENES no puede quedar negativo");
                }

                if (nuevoNumPagCarp < 0)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_INCONSISTENT_STATE",
                        "NUMPAG_CARP no puede quedar negativo");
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

                var diskFolderUpdateRows = await _writeRepository.UpdateDiskFolderPagesAsync(
                    snapshot.NombreGabinete,
                    lockedDocument.Disco,
                    nuevoNumPagCarp,
                    connection,
                    transaction);

                if (diskFolderUpdateRows != 1)
                {
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_CONCURRENCY_CONFLICT",
                        "No se actualizó exactamente una fila de NUMPAG_CARP");
                }

                var inventarioRows = 0;
                var indiceRows = 0;
                var expedienteIndiceRows = 0;
                var expedienteFoliosRows = 0;
                var unidadFoliosRows = 0;
                var workflowReplacementRows = 0;
                int? expedienteId = null;
                int? unidadConservacionId = null;
                int? tipoUnidadConservacion = null;
                StorageDeleteInventarioLinkRow? inventarioLinkForAudit = null;

                if (snapshot.HasProduccionRecord && snapshot.ProduccionRecordId > 0)
                {
                    var inventarioLink = await _writeRepository.ResolveInventarioLinkAsync(
                        snapshot.ProduccionRecordId,
                        connection,
                        transaction);

                    if (inventarioLink != null)
                    {
                        inventarioLinkForAudit = inventarioLink;
                        expedienteId = inventarioLink.IdExpediente;
                        unidadConservacionId = inventarioLink.IdUnidadConservacion;
                        tipoUnidadConservacion = inventarioLink.IdTipoUnidadConservacion;

                        inventarioRows = await _writeRepository.DeleteProduccionDocumentalAsync(
                            snapshot.ProduccionRecordId,
                            connection,
                            transaction);

                        if (inventarioRows != 1)
                        {
                            transaction.Rollback();
                            return StorageDeleteTransactionResult.Fail(
                                "DELETE_DB_CONCURRENCY_CONFLICT",
                                "No se eliminó exactamente una fila de producción documental");
                        }

                        indiceRows = await _writeRepository.DeleteIndiceElectronicoByInventarioAsync(
                            snapshot.ProduccionRecordId,
                            connection,
                            transaction);

                        if (inventarioLink.IdExpediente.HasValue && inventarioLink.IdExpediente.Value > 0)
                        {
                            var expediente = await _writeRepository.LockExpedienteAsync(
                                inventarioLink.IdExpediente.Value,
                                connection,
                                transaction);

                            if (expediente == null)
                            {
                                transaction.Rollback();
                                return StorageDeleteTransactionResult.Fail(
                                    "DELETE_DB_CONCURRENCY_CONFLICT",
                                    "No fue posible lockear expediente relacionado");
                            }

                            var nuevoOrdenIndice = Math.Max(0, expediente.OrdenIndice - 1);
                            var nuevaUltimaPaginaIndice = Math.Max(0, expediente.UltimaPaginaIndice - paginasLiberadas);
                            var numeroFoliosContenidosCalculado = expediente.NumeroFoliosContenidos - paginasLiberadas;
                            var foliosElectronicosCalculado = expediente.NumeroElectronicoContenido - paginasLiberadas;

                            if (numeroFoliosContenidosCalculado < 0 || foliosElectronicosCalculado < 0)
                            {
                                _logger.LogWarning(
                                    "Delete expediente folios clamped to zero requestId={RequestId} idAlmacen={IdAlmacen} idExpediente={IdExpediente} paginasLiberadas={PaginasLiberadas} numeroFoliosContenidosActual={NumeroFoliosContenidosActual} numeroElectronicoContenidoActual={NumeroElectronicoContenidoActual} numeroFoliosContenidosCalculado={NumeroFoliosContenidosCalculado} foliosElectronicosCalculado={FoliosElectronicosCalculado}",
                                    requestId,
                                    snapshot.IdAlmacen,
                                    expediente.IdExpediente,
                                    paginasLiberadas,
                                    expediente.NumeroFoliosContenidos,
                                    expediente.NumeroElectronicoContenido,
                                    numeroFoliosContenidosCalculado,
                                    foliosElectronicosCalculado);
                            }

                            var nuevoNumeroFoliosContenidos = Math.Max(0, numeroFoliosContenidosCalculado);
                            var nuevoFoliosElectronicosExpediente = Math.Max(0, foliosElectronicosCalculado);

                            expedienteIndiceRows = await _writeRepository.UpdateExpedienteIndiceAfterDeleteAsync(
                                expediente,
                                nuevoOrdenIndice,
                                nuevaUltimaPaginaIndice,
                                nuevoNumeroFoliosContenidos,
                                connection,
                                transaction);

                            if (expedienteIndiceRows != 1)
                            {
                                transaction.Rollback();
                                return StorageDeleteTransactionResult.Fail(
                                    "DELETE_DB_CONCURRENCY_CONFLICT",
                                    "No se actualizó exactamente una fila de índice expediente");
                            }

                            expedienteFoliosRows = await _writeRepository.UpdateExpedienteFoliosElectronicosAsync(
                                expediente.IdExpediente,
                                expediente.NumeroElectronicoContenido,
                                nuevoFoliosElectronicosExpediente,
                                connection,
                                transaction);

                            if (expedienteFoliosRows != 1)
                            {
                                transaction.Rollback();
                                return StorageDeleteTransactionResult.Fail(
                                    "DELETE_DB_CONCURRENCY_CONFLICT",
                                    "No se actualizó exactamente una fila de folios electrónicos del expediente");
                            }
                        }
                        else if (inventarioLink.IdUnidadConservacion.HasValue && inventarioLink.IdUnidadConservacion.Value > 0)
                        {
                            var unidad = await _writeRepository.LockUnidadConservacionAsync(
                                inventarioLink.IdUnidadConservacion.Value,
                                connection,
                                transaction);

                            if (unidad == null)
                            {
                                transaction.Rollback();
                                return StorageDeleteTransactionResult.Fail(
                                    "DELETE_DB_CONCURRENCY_CONFLICT",
                                    "No fue posible lockear unidad de conservación relacionada");
                            }

                            if (inventarioLink.IdTipoUnidadConservacion == 1)
                            {
                                var nuevoFoliosDigitalizados = unidad.NumeroDigitalizadoContenido - paginasLiberadas;
                                if (nuevoFoliosDigitalizados < 0)
                                {
                                    transaction.Rollback();
                                    return StorageDeleteTransactionResult.Fail(
                                        "DELETE_DB_INCONSISTENT_STATE",
                                        "Los folios digitalizados de unidad no pueden quedar negativos");
                                }

                                unidadFoliosRows = await _writeRepository.UpdateUnidadFoliosDigitalizadosAsync(
                                    unidad.IdUnidadConservacion,
                                    unidad.NumeroDigitalizadoContenido,
                                    nuevoFoliosDigitalizados,
                                    connection,
                                    transaction);
                            }
                            else
                            {
                                var nuevoFoliosElectronicos = unidad.NumeroElectronicoContenido - paginasLiberadas;
                                if (nuevoFoliosElectronicos < 0)
                                {
                                    transaction.Rollback();
                                    return StorageDeleteTransactionResult.Fail(
                                        "DELETE_DB_INCONSISTENT_STATE",
                                        "Los folios electrónicos de unidad no pueden quedar negativos");
                                }

                                unidadFoliosRows = await _writeRepository.UpdateUnidadFoliosElectronicosAsync(
                                    unidad.IdUnidadConservacion,
                                    unidad.NumeroElectronicoContenido,
                                    nuevoFoliosElectronicos,
                                    connection,
                                    transaction);
                            }

                            if (unidadFoliosRows != 1)
                            {
                                transaction.Rollback();
                                return StorageDeleteTransactionResult.Fail(
                                    "DELETE_DB_CONCURRENCY_CONFLICT",
                                    "No se actualizó exactamente una fila de unidad de conservación");
                            }
                        }
                    }
                }

                if (snapshot.WorkflowReplacementUpdate != null)
                {
                    if (string.IsNullOrWhiteSpace(snapshot.WorkflowReplacementUpdate.WorkflowDbAlias))
                    {
                        transaction.Rollback();
                        return StorageDeleteTransactionResult.Fail(
                            "DELETE_DB_INCONSISTENT_STATE",
                            "WorkflowDbAlias requerido para actualizar relación workflow");
                    }

                    workflowConnection = await _dbConnectionFactory.GetOpenConnectionAsync(
                        snapshot.WorkflowReplacementUpdate.WorkflowDbAlias);

                    if (workflowConnection.State != ConnectionState.Open)
                    {
                        transaction.Rollback();
                        return StorageDeleteTransactionResult.Fail(
                            "DELETE_DB_LOCK_FAILED",
                            "No fue posible abrir conexión workflow para transacción DB");
                    }

                    workflowTransaction = workflowConnection.BeginTransaction(IsolationLevel.Serializable);

                    workflowReplacementRows = await _workflowRelationRepository.UpdateWorkflowReplacementAsync(
                        snapshot.WorkflowReplacementUpdate,
                        workflowConnection,
                        workflowTransaction);

                    if (workflowReplacementRows != 1)
                    {
                        TryRollback(workflowTransaction, requestId);
                        transaction.Rollback();
                        return StorageDeleteTransactionResult.Fail(
                            "DELETE_DB_CONCURRENCY_CONFLICT",
                            "No se actualizó exactamente una fila de relación workflow");
                    }

                    _logger.LogInformation(
                        "Delete workflow replacement updated requestId={RequestId} idAlmacen={IdAlmacen} replacementId={ReplacementId} idTareaWorkflow={IdTareaWorkflow}",
                        requestId,
                        snapshot.IdAlmacen,
                        snapshot.WorkflowReplacementUpdate.ReplacementDocumentId,
                        snapshot.WorkflowReplacementUpdate.IdTareaWorkflow);
                }

                context.DeleteAuditRutDocu = await ResolveDeleteAuditRutDocuAsync(
                    context,
                    lockedDocument,
                    cancellationToken);
                context.DeleteAuditTipologiaDocumental = ResolveDeleteAuditTipologiaDocumental(
                    snapshot,
                    inventarioLinkForAudit);

                var logRows = await _writeRepository.InsertDeleteLogAsync(
                    snapshot,
                    context,
                    lockedDocument,
                    connection,
                    transaction);

                if (logRows != 1)
                {
                    TryRollback(workflowTransaction, requestId);
                    transaction.Rollback();
                    return StorageDeleteTransactionResult.Fail(
                        "DELETE_DB_MUTATION_FAILED",
                        "No se pudo insertar auditoría en logdocuarchi");
                }

                transaction.Commit();
                workflowTransaction?.Commit();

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
                    Carpeta = lockedDocument.Carpeta,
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
                        ["update_disk_folder_pages"] = diskFolderUpdateRows,
                        ["annul_inventario"] = inventarioRows,
                        ["delete_indice"] = indiceRows,
                        ["update_expediente_indice"] = expedienteIndiceRows,
                        ["update_expediente_folios"] = expedienteFoliosRows,
                        ["update_unidad_folios"] = unidadFoliosRows,
                        ["update_workflow_replacement"] = workflowReplacementRows,
                        ["insert_log"] = logRows
                    },
                    WorkflowReplacementDocumentId = snapshot.WorkflowReplacementUpdate?.ReplacementDocumentId,
                    InventarioRecordId = snapshot.HasProduccionRecord && snapshot.ProduccionRecordId > 0
                        ? snapshot.ProduccionRecordId
                        : null,
                    ExpedienteId = expedienteId,
                    UnidadConservacionId = unidadConservacionId,
                    IdTipoUnidadConservacion = tipoUnidadConservacion
                });
            }
            catch (Exception ex)
            {
                TryRollback(workflowTransaction, requestId);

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
                workflowTransaction?.Dispose();
                workflowConnection?.Dispose();
                transaction?.Dispose();
                connection?.Dispose();
            }
        }

        private async Task<string> ResolveDeleteAuditRutDocuAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteLockedDocumentRow lockedDocument,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var route = await _routeRepository.GetRouteAsync(context.NombreGabinete, context.DefaultDbAlias);
                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    return string.Empty;
                }

                var gabinete = context.NombreGabinete.Trim().ToUpperInvariant();
                var folder = _folderPolicy.ResolveFolder(
                    route.RutaAlmacenamiento,
                    gabinete,
                    lockedDocument.Disco,
                    lockedDocument.Carpeta);

                var fileName = $"DIG{lockedDocument.IdAlmacen.ToString("D8", CultureInfo.InvariantCulture)}.PDF";
                return Path.Combine(folder.RutaFinal, fileName)
                    .Replace('\\', '/');
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Delete audit RUT_DOCU physical path could not be resolved requestId={RequestId} idAlmacen={IdAlmacen} gabinete={Gabinete}",
                    context.RequestId,
                    context.IdAlmacen,
                    context.NombreGabinete);
                return string.Empty;
            }
        }

        private static string ResolveDeleteAuditTipologiaDocumental(
            StorageDeleteSnapshot snapshot,
            StorageDeleteInventarioLinkRow? inventarioLink)
        {
            if (!string.IsNullOrWhiteSpace(inventarioLink?.DescripcionTipoDocumento))
            {
                return inventarioLink.DescripcionTipoDocumento.Trim();
            }

            if (inventarioLink?.IdTipoDocumento.HasValue == true && inventarioLink.IdTipoDocumento.Value > 0)
            {
                return inventarioLink.IdTipoDocumento.Value.ToString(CultureInfo.InvariantCulture);
            }

            return snapshot.TipoDocumento?.Trim() ?? string.Empty;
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

