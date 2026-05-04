using System;
using System.Data;
using System.Diagnostics;
using System.Linq;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Disk;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.UnidadConservacion;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction
{
    public sealed class StorageTransactionCoordinator : IStorageTransactionCoordinator
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageIdentityAllocator _identityAllocator;
        private readonly IGabineteStorageRepository _gabineteStorageRepository;
        private readonly IInventarioDocumentalRepository _inventarioDocumentalRepository;
        private readonly IExpedienteRepository _expedienteRepository;
        private readonly IUnidadConservacionRepository _unidadConservacionRepository;
        private readonly IIndiceElectronicoRepository _indiceElectronicoRepository;
        private readonly IIndiceElectronicoCalculator _indiceElectronicoCalculator;
        private readonly IIndiceElectronicoBuilder _indiceElectronicoBuilder;
        private readonly IStorageDiskQuotaRepository _storageDiskQuotaRepository;
        private readonly IWorkflowStorageLogRepository _workflowStorageLogRepository;
        private readonly IWorkflowStorageLogBuilder _workflowStorageLogBuilder;
        private readonly ILogger<StorageTransactionCoordinator> _logger;

        public StorageTransactionCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageIdentityAllocator identityAllocator,
            IGabineteStorageRepository gabineteStorageRepository,
            IInventarioDocumentalRepository inventarioDocumentalRepository,
            IExpedienteRepository expedienteRepository,
            IUnidadConservacionRepository unidadConservacionRepository,
            IIndiceElectronicoRepository indiceElectronicoRepository,
            IIndiceElectronicoCalculator indiceElectronicoCalculator,
            IIndiceElectronicoBuilder indiceElectronicoBuilder,
            IWorkflowStorageLogRepository workflowStorageLogRepository,
            IWorkflowStorageLogBuilder workflowStorageLogBuilder,
            IStorageDiskQuotaRepository storageDiskQuotaRepository,
            ILogger<StorageTransactionCoordinator> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _identityAllocator = identityAllocator;
            _gabineteStorageRepository = gabineteStorageRepository;
            _inventarioDocumentalRepository = inventarioDocumentalRepository;
            _expedienteRepository = expedienteRepository;
            _unidadConservacionRepository = unidadConservacionRepository;
            _indiceElectronicoRepository = indiceElectronicoRepository;
            _indiceElectronicoCalculator = indiceElectronicoCalculator;
            _indiceElectronicoBuilder = indiceElectronicoBuilder;
            _workflowStorageLogRepository = workflowStorageLogRepository;
            _workflowStorageLogBuilder = workflowStorageLogBuilder;
            _storageDiskQuotaRepository = storageDiskQuotaRepository;
            _logger = logger;
        }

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
            long? inventarioId = null;
            var diskUsageUpdated = false;
            var workflowLogInserted = false;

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

                reservation = await _identityAllocator.ReserveAsync(context, connection, transaction);

                var gabineteModel = BuildGabineteInsertModel(context, reservation);
                await _gabineteStorageRepository.InsertAsync(gabineteModel, connection, transaction);

                var inventarioModel = BuildInventarioInsertModel(context, reservation);
                inventarioId = await _inventarioDocumentalRepository.InsertAsync(inventarioModel, connection, transaction);

                await ExecuteExpedienteIndicePhaseAsync(context, inventarioId.Value, connection, transaction);

                var diskStatus = await _storageDiskQuotaRepository.LockDiskStatusAsync(
                    context.NombreGabinete,
                    reservation.Identity.Disco,
                    connection,
                    transaction);

                if (diskStatus == null)
                {
                    throw new StorageTransactionException("No existe configuracion de disco_detalle para la reserva actual");
                }

                var numeroPaginasDocumento = ResolveNumeroPaginasDocumento(context);
                var nuevoNumeroImagenes = checked(diskStatus.NumeroImagenes + numeroPaginasDocumento);

                _logger.LogInformation(
                    "disk quota update iniciado requestId={RequestId} disco={Disco} numeroImagenesActual={NumeroImagenesActual} numeroImagenesNuevo={NumeroImagenesNuevo} numPagCarpNuevo={NumPagCarpNuevo}",
                    context.RequestId,
                    reservation.Identity.Disco,
                    diskStatus.NumeroImagenes,
                    nuevoNumeroImagenes,
                    reservation.NewFolderPages);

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

                workflowLogInserted = await TryInsertWorkflowLogAsync(context, reservation, inventarioId, connection, transaction);

                transaction.Commit();
                stopwatch.Stop();

                return new StorageTransactionResult
                {
                    IdentityReservation = reservation,
                    IdRegistroProduccionDocumental = inventarioId,
                    Success = true,
                    Estado = StorageDocumentState.Reserved,
                    RequestId = context.RequestId,
                    FechaEjecucion = DateTime.UtcNow,
                    DuracionMs = stopwatch.ElapsedMilliseconds,
                    DiskUsageUpdated = diskUsageUpdated,
                    WorkflowLogInserted = workflowLogInserted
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
            long? inventarioId,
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

            var transactionResult = new StorageTransactionResult
            {
                IdAlmacen = reservation.Identity.IdAlmacen,
                IdentityReservation = reservation,
                IdRegistroProduccionDocumental = inventarioId,
                Success = true,
                Estado = StorageDocumentState.Reserved,
                RequestId = context.RequestId,
                FechaEjecucion = DateTime.UtcNow,
                DuracionMs = 0,
                DiskUsageUpdated = false,
                WorkflowLogInserted = false
            };

            var model = _workflowStorageLogBuilder.Build(context, transactionResult);
            await _workflowStorageLogRepository.InsertAsync(model, connection, transaction);

            _logger.LogInformation(
                "workflow log insertado requestId={RequestId} idTareaWorkflow={IdTareaWorkflow} idAlmacen={IdAlmacen}",
                context.RequestId,
                workflow.IdTareaWorkflow.Value,
                reservation.Identity.IdAlmacen);

            return true;
        }

        private static int ResolveNumeroPaginasDocumento(StorageContext context)
        {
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

        private static GabineteInsertModel BuildGabineteInsertModel(
            StorageContext context,
            StorageIdentityReservationResult reservation)
        {
            var command = context.Command ?? throw new StorageTransactionException("No existe comando de almacenamiento en el contexto");
            var paginasDocumento = ResolveNumeroPaginasDocumento(context);
            var tipoDocumento = command.Trd?.IdTipoDocumento ?? 0;

            if (tipoDocumento <= 0)
            {
                throw new StorageTransactionException("IdTipoDocumento requerido para inserción de gabinete");
            }

            var camposDinamicos = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var camposIndexacion = context.EffectiveCamposIndexacion.Count > 0
                ? context.EffectiveCamposIndexacion
                : command.CamposIndexacion;

            foreach (var campo in camposIndexacion)
            {
                if (camposDinamicos.ContainsKey(campo.NombreCampo))
                {
                    throw new StorageTransactionException($"Campo de indexación duplicado: {campo.NombreCampo}");
                }

                camposDinamicos[campo.NombreCampo] = campo.Valor;
            }

            return new GabineteInsertModel
            {
                NombreGabinete = context.NombreGabinete,
                IdAlmacen = reservation.Identity.IdAlmacen,
                Disco = reservation.Identity.Disco,
                Paginas = paginasDocumento,
                TipoDocumento = tipoDocumento,
                Carpeta = reservation.Identity.Carpeta,
                Usuario = context.Usuario,
                Fecha = DateTime.UtcNow,
                CamposDinamicos = camposDinamicos
            };
        }

        private static InventarioInsertModel BuildInventarioInsertModel(
            StorageContext context,
            StorageIdentityReservationResult reservation)
        {
            var command = context.Command ?? throw new StorageTransactionException("No existe comando de almacenamiento en el contexto");
            var inventario = command.Inventario ?? throw new StorageTransactionException("Inventario requerido para inserción documental");
            var paginasDocumento = ResolveNumeroPaginasDocumento(context);

            var formato = command.Documentos
                .Select(d => d.Extension)
                .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?
                .Trim() ?? string.Empty;

            return new InventarioInsertModel
            {
                IdUsuarioGestion = inventario.IdUsuarioGestion > 0 ? inventario.IdUsuarioGestion : context.UsuarioId,
                IdEmpresa = inventario.IdEmpresa,
                Radicado = inventario.Radicado,
                FullText = command.FullText,
                NumeroFolios = paginasDocumento,
                IdAlmacen = reservation.Identity.IdAlmacen,
                NombreGabinete = context.NombreGabinete,
                Formato = formato,
                Tamano = string.Empty
            };
        }

        private async Task ExecuteExpedienteIndicePhaseAsync(
            StorageContext context,
            long idRegistroProduccionDocumental,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var expedienteRequest = context.Command?.Expediente;
            if (expedienteRequest?.IdExpediente == null || expedienteRequest?.IdUnidadConservacion == null)
            {
                _logger.LogInformation(
                    "fase expediente/indice omitida requestId={RequestId} motivo=ids_no_informados",
                    context.RequestId);
                return;
            }

            var idExpediente = expedienteRequest.IdExpediente.Value;
            var idUnidad = expedienteRequest.IdUnidadConservacion.Value;

            var expediente = await _expedienteRepository.LockExpedienteAsync(idExpediente, connection, transaction);
            if (expediente == null)
            {
                throw new StorageTransactionException($"Expediente no encontrado: {idExpediente}");
            }

            if (expediente.EstadoExpediente != 1)
            {
                throw new StorageTransactionException($"Expediente inactivo/cerrado: {idExpediente}");
            }

            if (expediente.EstadoExpedienteElectronico != 1)
            {
                throw new StorageTransactionException($"Expediente electrónico inactivo: {idExpediente}");
            }

            if (expediente.IdUnidadConservacion.HasValue && expediente.IdUnidadConservacion.Value != idUnidad)
            {
                throw new StorageTransactionException(
                    $"Unidad de conservación no corresponde al expediente. expediente={idExpediente} unidadEsperada={expediente.IdUnidadConservacion.Value} unidadRecibida={idUnidad}");
            }

            var unidad = await _unidadConservacionRepository.LockAsync(idUnidad, connection, transaction);
            if (unidad == null)
            {
                throw new StorageTransactionException($"Unidad de conservación no encontrada: {idUnidad}");
            }

            if (unidad.EstadoUnidadConservacion != 1)
            {
                throw new StorageTransactionException($"Unidad de conservación inactiva/cerrada: {idUnidad}");
            }

            var numeroFolios = ResolveNumeroPaginasDocumento(context);
            var calculation = _indiceElectronicoCalculator.Calculate(expediente, numeroFolios);

            _logger.LogInformation(
                "indice calculado requestId={RequestId} idExpediente={IdExpediente} idUnidad={IdUnidad} nuevoOrden={NuevoOrden} paginaInicial={PaginaInicial} paginaFinal={PaginaFinal}",
                context.RequestId,
                expediente.IdExpediente,
                unidad.IdUnidadConservacion,
                calculation.NuevoOrden,
                calculation.PaginaInicial,
                calculation.PaginaFinal);

            var rowsExpediente = await _expedienteRepository.UpdateIndiceAsync(expediente, calculation, connection, transaction);
            if (rowsExpediente != 1)
            {
                throw new StorageTransactionException("Conflicto de concurrencia al actualizar expediente_archivo");
            }

            var rowsUnidad = await _unidadConservacionRepository.UpdateFoliosAsync(unidad, calculation, connection, transaction);
            if (rowsUnidad != 1)
            {
                throw new StorageTransactionException("Conflicto de concurrencia al actualizar unidad_conservacion");
            }

            var indiceInsertModel = _indiceElectronicoBuilder.Build(
                context,
                idRegistroProduccionDocumental,
                expediente,
                calculation);

            await _indiceElectronicoRepository.InsertAsync(indiceInsertModel, connection, transaction);
        }
    }
}
