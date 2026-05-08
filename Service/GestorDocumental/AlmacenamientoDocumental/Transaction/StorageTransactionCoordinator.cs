using System;
using System.Data;
using System.Diagnostics;
using System.Linq;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Disk;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction
{
    public sealed class StorageTransactionCoordinator : IStorageTransactionCoordinator
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageIdentityAllocator _identityAllocator;
        private readonly IStorageDiskQuotaRepository _storageDiskQuotaRepository;
        private readonly IInventarioDocumentalBuilder? _inventarioBuilder;
        private readonly IInventarioDocumentalRepository? _inventarioRepository;
        private readonly IStorageNamingService? _namingService;
        private readonly IExpedienteUnidadLegacyService? _expedienteUnidadLegacyService;
        private readonly IWorkflowStorageLogService? _workflowStorageLogService;
        private readonly IStoragePhysicalPathService? _storagePhysicalPathService;
        private readonly ILogger<StorageTransactionCoordinator> _logger;

        public StorageTransactionCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageIdentityAllocator identityAllocator,
            IStorageDiskQuotaRepository storageDiskQuotaRepository,
            ILogger<StorageTransactionCoordinator> logger,
            IWorkflowStorageLogService? workflowStorageLogService = null,
            IInventarioDocumentalBuilder? inventarioBuilder = null,
            IInventarioDocumentalRepository? inventarioRepository = null,
            IStorageNamingService? namingService = null,
            IExpedienteUnidadLegacyService? expedienteUnidadLegacyService = null,
            IStoragePhysicalPathService? storagePhysicalPathService = null)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _identityAllocator = identityAllocator;
            _storageDiskQuotaRepository = storageDiskQuotaRepository;
            _logger = logger;
            _inventarioBuilder = inventarioBuilder;
            _inventarioRepository = inventarioRepository;
            _namingService = namingService;
            _expedienteUnidadLegacyService = expedienteUnidadLegacyService;
            _workflowStorageLogService = workflowStorageLogService;
            _storagePhysicalPathService = storagePhysicalPathService;
        }
        /// <summary>
        ///ResolveNumeroPaginas:Implementa la validación del numero de páginas del documento a almacenar, si el contexto no tiene el numero de paginas se intenta resolver a partir del comando, si el comando no tiene el numero de paginas se intenta resolver a partir de la suma de las paginas de los documentos, 
        ///si no se puede resolver el numero de paginas se lanza una excepcion y se revierte la transaccion, si el numero de paginas no viene en en el contexto en la variale PhysicalMetadata.NumeroPaginas se asume que el numero de paginas del numero de matriz de documentos a almacenar
        ///LockByGabinenteAsync: Implementa el bloqueo de la tabla SYSTEM1 para bloquear los valores ProxId, Disco, Numcarpetas, NumeroPaginas
        ///Calculate : Implementa el calculo del nuevo numero de imagenes y paginas de carpeta a partir de la reserva realizada y el numero de paginas del documento a almacenar, si el nuevo numero de imagenes supera el limite de 300 incrementa el valor de 
        ///la variable NumPagCarp en 1 por cada 300 imagenes, por ejemplo si el nuevo numero de imagenes es 350 se incrementa NumPagCarp en 1, si el nuevo numero de imagenes es 650 se incrementa NumPagCarp en 2, si el nuevo numero de imagenes es 250 se incrementa NumPagCarp en 0
        ///Incremetna en 1 numero de proxid
        /// </summary>
        /// <param name="context"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentNullException"></exception>
        /// <exception cref="StorageTransactionException"></exception>
        public async Task<StorageTransactionResult> ExecuteAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (context.Command == null)
            {
                throw new StorageTransactionException("No existe comando de almacenamiento en el contexto");
            }

            var stopwatch = Stopwatch.StartNew();
            IDbConnection? connection = null;
            IDbTransaction? transaction = null;

            StorageIdentityReservationResult? reservation = null;
            var diskUsageUpdated = false;
            var workflowLogInserted = false;
            long? idRegistroProduccion = null;
            ExpedienteUnidadLegacyResult? expedienteUnidadResult = null;

            try
            {
                connection = await _dbConnectionFactory.GetOpenConnectionAsync(context.DefaultDbAlias);
                if (connection.State != ConnectionState.Open)
                {
                    throw new StorageTransactionException("No se pudo abrir la conexion para StorageTransactionCoordinator");
                }

                transaction = connection.BeginTransaction(IsolationLevel.Serializable);

                _logger.LogInformation(
                    "Inicio fase transaccional requestId={RequestId} alias={Alias} usuarioId={UsuarioId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.DefaultDbAlias,
                    context.UsuarioId,
                    context.NombreGabinete);
                ///// Fase 1: Reservar identidad y actualizar cuota de disco y paginas 
              
                reservation = await _identityAllocator.ReserveAsync(context, connection, transaction);

                var diskStatus = await _storageDiskQuotaRepository.LockDiskStatusAsync(
                    context.NombreGabinete,
                    reservation.Identity.Disco,
                    connection,
                    transaction);

                if (diskStatus == null)
                {
                    throw new StorageTransactionException("No existe configuracion de disco_detalle para la reserva actual");
                }
                //// Fase 2: Calcular nuevo numero de imagenes y paginas de carpeta y actualizar disco_detalle
                var numeroPaginasDocumento = ResolveNumeroPaginasDocumento(context);
                var nuevoNumeroImagenes = checked(diskStatus.NumeroImagenes + numeroPaginasDocumento);

                _logger.LogInformation(
                    "disk quota update iniciado requestId={RequestId} disco={Disco} numeroImagenesActual={NumeroImagenesActual} numeroImagenesNuevo={NumeroImagenesNuevo} numPagCarpNuevo={NumPagCarpNuevo}",
                    context.RequestId,
                    reservation.Identity.Disco,
                    diskStatus.NumeroImagenes,
                    nuevoNumeroImagenes,
                    reservation.NewFolderPages);
                ///// Si el nuevo numero de imagenes supera el limite de 300 incrementa el valor de la variable NumPagCarp en 1 por cada 300 imagenes, por ejemplo si el nuevo numero de imagenes es 350 se incrementa NumPagCarp en 1, si el nuevo numero de imagenes es 650 se incrementa NumPagCarp en 2,
                ///si el nuevo numero de imagenes es 250 se incrementa NumPagCarp en 0
                var rows = await _storageDiskQuotaRepository.UpdateDiskUsageAsync(
                    new DiskQuotaUpdateModel
                    {
                        Disco = reservation.Identity.Disco,
                        NombreGabinete = context.NombreGabinete,
                        NuevoNumeroImagenes = nuevoNumeroImagenes,
                        NuevoNumPagCarp = reservation.NewFolderPages
                    },
                    connection,
                    transaction);

                if (rows != 1)
                {
                    throw new StorageTransactionException("Conflicto de concurrencia al actualizar disco_detalle");
                }

                diskUsageUpdated = true;

                _logger.LogInformation(
                    "disk quota update OK requestId={RequestId} disco={Disco}",
                    context.RequestId,
                    reservation.Identity.Disco);

                idRegistroProduccion = await TryInsertInventarioAsync(context, reservation, connection, transaction);
                expedienteUnidadResult = await TryExecuteExpedienteUnidadLegacyAsync(context, connection, transaction);
                workflowLogInserted = await TryInsertWorkflowLogAsync(context, reservation, connection, transaction);

                transaction.Commit();
                stopwatch.Stop();

                return new StorageTransactionResult
                {
                    IdentityReservation = reservation,
                    IdRegistroProduccionDocumental = idRegistroProduccion,
                    Success = true,
                    Estado = StorageDocumentState.Reserved,
                    RequestId = context.RequestId,
                    FechaEjecucion = DateTime.UtcNow,
                    DuracionMs = stopwatch.ElapsedMilliseconds,
                    DiskUsageUpdated = diskUsageUpdated,
                    WorkflowLogInserted = workflowLogInserted,
                    ExpedienteUnidadResult = expedienteUnidadResult
                };
            }
            catch (Exception ex)
            {
                try
                {
                    transaction?.Rollback();
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogWarning(
                        rollbackEx,
                        "Rollback fallo requestId={RequestId}",
                        context.RequestId);
                }

                _logger.LogError(
                    ex,
                    "Error transaccional requestId={RequestId} diskUsageUpdated={DiskUsageUpdated} workflowLogInserted={WorkflowLogInserted}",
                    context.RequestId,
                    diskUsageUpdated,
                    workflowLogInserted);

                if (ex is StorageTransactionException)
                {
                    throw;
                }

                throw new StorageTransactionException("Error ejecutando StorageTransactionCoordinator", ex);
            }
            finally
            {
                transaction?.Dispose();
                connection?.Dispose();
            }
        }

        private async Task<bool> TryInsertWorkflowLogAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var workflow = context.Command?.Workflow;
            if (workflow == null)
            {
                _logger.LogInformation("workflow log omitido/no aplica requestId={RequestId}", context.RequestId);
                return false;
            }

            if (!workflow.IdTareaWorkflow.HasValue)
            {
                _logger.LogWarning(
                    "workflow informado incompleto requestId={RequestId} motivo=IdTareaWorkflowNull",
                    context.RequestId);
                return false;
            }

            if (workflow.IdTareaWorkflow.Value <= 0)
            {
                _logger.LogInformation(
                    "workflow log omitido/no aplica requestId={RequestId} idTareaWorkflow={IdTareaWorkflow}",
                    context.RequestId,
                    workflow.IdTareaWorkflow.Value);
                return false;
            }

            if (_workflowStorageLogService == null)
            {
                _logger.LogWarning(
                    "workflow informado pero servicio de log no configurado requestId={RequestId} idTareaWorkflow={IdTareaWorkflow}",
                    context.RequestId,
                    workflow.IdTareaWorkflow.Value);
                return false;
            }

            if (_namingService == null || _storagePhysicalPathService == null)
            {
                throw new StorageTransactionException("Dependencias de workflow log no configuradas");
            }

            var extension = context.PhysicalMetadata?.Formato;
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = context.Command?.Documentos?.FirstOrDefault()?.Extension;
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".dat";
            }

            var naming = _namingService.Generate(
                reservation.Identity.IdAlmacen,
                extension,
                context.Command?.Inventario?.SegundoNombreDocumento);

            var physicalPath = await _storagePhysicalPathService.ResolveAsync(context, reservation.Identity);

            await _workflowStorageLogService.ExecuteAsync(
                context,
                reservation.Identity,
                naming,
                physicalPath,
                connection,
                transaction);

            _logger.LogInformation(
                "workflow log insertado requestId={RequestId} idTareaWorkflow={IdTareaWorkflow} idAlmacen={IdAlmacen}",
                context.RequestId,
                workflow.IdTareaWorkflow.Value,
                reservation.Identity.IdAlmacen);

            return true;
        }

        private async Task<long?> TryInsertInventarioAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var aplicaInventario = context.ResolvedOptions?.AplicaInventarioDocumental == true;
            if (!aplicaInventario)
            {
                _logger.LogInformation("inventario documental omitido/no aplica requestId={RequestId}", context.RequestId);
                return null;
            }

            if (_inventarioBuilder == null || _inventarioRepository == null || _namingService == null)
            {
                throw new StorageTransactionException("Dependencias de inventario no configuradas");
            }

            var extension = context.PhysicalMetadata?.Formato;
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = context.Command?.Documentos?.FirstOrDefault()?.Extension;
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".dat";
            }

            var naming = _namingService.Generate(
                reservation.Identity.IdAlmacen,
                extension,
                context.Command?.Inventario?.SegundoNombreDocumento);

            var buildResult = _inventarioBuilder.Build(context, reservation.Identity, naming);
            if (!buildResult.ShouldInsert || buildResult.Model == null)
            {
                _logger.LogInformation("inventario documental build sin insercion requestId={RequestId}", context.RequestId);
                return null;
            }

            var id = await _inventarioRepository.InsertAsync(buildResult.Model, connection, transaction);

            _logger.LogInformation(
                "inventario documental insertado requestId={RequestId} idRegistroProduccion={IdRegistroProduccion} idAlmacen={IdAlmacen}",
                context.RequestId,
                id,
                reservation.Identity.IdAlmacen);

            return id;
        }

        private async Task<ExpedienteUnidadLegacyResult?> TryExecuteExpedienteUnidadLegacyAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var aplicaUnidad = context.ResolvedOptions?.AplicaUnidadConservacion == true;
            if (!aplicaUnidad)
            {
                _logger.LogInformation("expediente/unidad legacy omitido/no aplica requestId={RequestId}", context.RequestId);
                return null;
            }

            if (_expedienteUnidadLegacyService == null)
            {
                throw new StorageTransactionException("Dependencias de expediente/unidad legacy no configuradas");
            }

            var result = await _expedienteUnidadLegacyService.ExecuteAsync(context, connection, transaction);
            context.ExpedienteUnidadResult = result;

            _logger.LogInformation(
                "expediente/unidad legacy ejecutado requestId={RequestId} ejecutado={Ejecutado} tipoUnidad={TipoUnidad} folios={Folios}",
                context.RequestId,
                result.Ejecutado,
                result.IdTipoUnidadDocumental,
                result.NumeroFolios);

            return result;
        }

        private static int ResolveNumeroPaginasDocumento(StorageContext context)
        {
            if (context.PhysicalMetadata?.NumeroPaginas > 0)
            {
                return context.PhysicalMetadata.NumeroPaginas;
            }

            var command = context.Command;
            if (command == null)
            {
                throw new StorageTransactionException("No existe comando para calcular numero de paginas");
            }

            if (command.NumeroPaginasDeclaradas > 0)
            {
                return command.NumeroPaginasDeclaradas;
            }

            var paginas = command.Documentos?.Sum(d => d.NumeroPaginas) ?? 0;
            if (paginas <= 0)
            {
                throw new StorageTransactionException("No se puede actualizar disco_detalle sin numero de paginas valido");
            }

            return paginas;
        }
    }
}
