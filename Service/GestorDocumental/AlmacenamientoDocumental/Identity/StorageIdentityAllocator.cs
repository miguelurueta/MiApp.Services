using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Data;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Disk;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.SystemStorage;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public sealed class StorageIdentityAllocator : IStorageIdentityAllocator
    {
        private readonly ISystemStorageRepository _systemStorageRepository;
        private readonly IStorageIdentityPolicy _identityPolicy;
        private readonly IStorageDiskQuotaRepository _storageDiskQuotaRepository;
        private readonly IStorageDiskQuotaPolicy _storageDiskQuotaPolicy;
        private readonly ILogger<StorageIdentityAllocator> _logger;

        public StorageIdentityAllocator(
            ISystemStorageRepository systemStorageRepository,
            IStorageIdentityPolicy identityPolicy,
            IStorageDiskQuotaRepository storageDiskQuotaRepository,
            IStorageDiskQuotaPolicy storageDiskQuotaPolicy,
            ILogger<StorageIdentityAllocator> logger)
        {
            _systemStorageRepository = systemStorageRepository;
            _identityPolicy = identityPolicy;
            _storageDiskQuotaRepository = storageDiskQuotaRepository;
            _storageDiskQuotaPolicy = storageDiskQuotaPolicy;
            _logger = logger;
        }
       /// <summary>
       /// Reserves a new storage identity for a document within the specified storage context, ensuring all necessary
       /// resources are available and concurrency is managed.
       /// </summary>
       /// <remarks>This method performs the reservation within the provided transaction and ensures that
       /// all necessary records are locked to prevent concurrent modifications. The caller is responsible for managing
       /// the transaction's lifetime and committing or rolling back as appropriate.</remarks>
       /// <param name="context">The storage context containing information about the current request, including the target cabinet and user
       /// details. Cannot be null.</param>
       /// <param name="connection">An open database connection to be used for the reservation operation. The connection must be open and cannot
       /// be null.</param>
       /// <param name="transaction">The database transaction within which the reservation will be performed. Cannot be null.</param>
       /// <returns>A task that represents the asynchronous operation. The task result contains a
       /// StorageIdentityReservationResult with details of the reserved storage identity.</returns>
       /// <exception cref="ArgumentNullException">Thrown if context, connection, or transaction is null.</exception>
       /// <exception cref="StorageTransactionException">Thrown if the database connection is not open, if the required system configuration does not exist for the
       /// specified cabinet, or if a concurrency conflict occurs during the reservation update.</exception>
        public async Task<StorageIdentityReservationResult> ReserveAsync(
            StorageContext context,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (connection == null)
            {
                throw new ArgumentNullException(nameof(connection));
            }

            if (connection.State != ConnectionState.Open)
            {
                throw new StorageTransactionException("La conexion debe estar abierta para reservar identidad");
            }

            if (transaction == null)
            {
                throw new ArgumentNullException(nameof(transaction));
            }
            //// Se resuelve el numero de paginas del documento a partir del contexto, validando que sea un valor positivo
            var paginasDocumento = ResolveNumeroPaginasDocumento(context);

            _logger.LogInformation(
                "Inicio reserva identidad requestId={RequestId} alias={Alias} usuarioId={UsuarioId} nombreGabinete={NombreGabinete}",
                context.RequestId,
                context.DefaultDbAlias,
                context.UsuarioId,
                context.NombreGabinete);
            var perfContext = new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdExpediente = context.Command?.StorageExpediente?.IdExpediente
            };
            ///// Se bloquea el registro de system1 para el gabinete, obteniendo la informacion necesaria para calcular la reserva
            var systemRow = await StorageStageTimer.MeasureAsync(
                _logger,
                "identityReservation.lockSystem1",
                perfContext,
                () => _systemStorageRepository.LockByGabineteAsync(
                    context.NombreGabinete,
                    connection,
                    transaction));

            if (systemRow == null)
            {
                throw new StorageTransactionException("No existe configuracion system1 para el gabinete");
            }

            _logger.LogInformation(
                "system1 bloqueado requestId={RequestId} disco={Disco} proxId={ProxId} carpeta={Carpeta} numPagCarp={NumPagCarp}",
                context.RequestId,
                systemRow.Disco,
                systemRow.ProxId,
                systemRow.NumCarp,
                systemRow.NumPagCarp);
            
            var reservation = _identityPolicy.Calculate(systemRow, paginasDocumento);
            LogFolderPolicyWarningIfNeeded(context, systemRow, reservation, paginasDocumento);

            var identityPerfContext = perfContext.WithStorageIdentity(
                reservation.Identity.IdAlmacen,
                reservation.Identity.Disco,
                reservation.Identity.Carpeta);
            var diskStatus = await StorageStageTimer.MeasureAsync(
                _logger,
                "identityReservation.lockDiskQuota",
                identityPerfContext,
                () => _storageDiskQuotaRepository.LockDiskStatusAsync(
                    context.NombreGabinete,
                    reservation.Identity.Disco,
                    connection,
                    transaction));
            ///// Se valida que el disco tenga capacidad disponible para la reserva, lanzando una excepcion si no es asi
            _storageDiskQuotaPolicy.ValidateDiskAvailable(diskStatus, systemRow.TamDisc);
            if (diskStatus == null)
            {
                throw new StorageTransactionException("No existe configuracion de disco_detalle para la reserva actual");
            }

            _logger.LogInformation(
                "disco_detalle bloqueado requestId={RequestId} disco={Disco} tamDisc={TamDisc} numeroImagenes={NumeroImagenes}",
                context.RequestId,
                diskStatus?.Disco,
                systemRow.TamDisc,
                diskStatus?.NumeroImagenes);

            var rows = await StorageStageTimer.MeasureAsync(
                _logger,
                "identityReservation.updateSystem1",
                identityPerfContext,
                () => _systemStorageRepository.UpdateReservationAsync(
                    context.NombreGabinete,
                    reservation,
                    connection,
                    transaction));

            if (rows != 1)
            {
                throw new StorageTransactionException("Conflicto de concurrencia al actualizar system1");
            }

            var nuevoNumeroImagenes = checked(diskStatus!.NumeroImagenes + paginasDocumento);
            var diskRows = await StorageStageTimer.MeasureAsync(
                _logger,
                "identityReservation.updateDiskQuota",
                identityPerfContext,
                () => _storageDiskQuotaRepository.UpdateDiskUsageAsync(
                    new DiskQuotaUpdateModel
                    {
                        Disco = reservation.Identity.Disco,
                        NombreGabinete = context.NombreGabinete,
                        NuevoNumeroImagenes = nuevoNumeroImagenes,
                        NuevoNumPagCarp = reservation.NewFolderPages
                    },
                    connection,
                    transaction));

            if (diskRows != 1)
            {
                throw new StorageTransactionException("Conflicto de concurrencia al actualizar disco_detalle");
            }

            _logger.LogInformation(
                "reserva identidad actualizada requestId={RequestId} idAlmacen={IdAlmacen} proxIdAnterior={PreviousProxId} proxIdNuevo={NewProxId} carpetaAnterior={PreviousFolder} carpetaNueva={NewFolder} numeroImagenesNuevo={NumeroImagenesNuevo}",
                context.RequestId,
                reservation.Identity.IdAlmacen,
                reservation.PreviousProxId,
                reservation.NewProxId,
                reservation.PreviousFolder,
                reservation.NewFolder,
                nuevoNumeroImagenes);

            return reservation;
        }

        private static int ResolveNumeroPaginasDocumento(StorageContext context)
        {
            if (context.PhysicalMetadata?.NumeroPaginas > 0)
            {
                return context.PhysicalMetadata.NumeroPaginas;
            }

            var paginasDocumento = context.Command?.StorageDocumentos?.Sum(d => d.NumeroPaginas) ?? 0;
            if (paginasDocumento <= 0)
            {
                throw new StorageTransactionException("No se puede reservar identidad sin numero de paginas valido");
            }

            return paginasDocumento;
        }

        private void LogFolderPolicyWarningIfNeeded(
            StorageContext context,
            SystemStorageRow systemRow,
            StorageIdentityReservationResult reservation,
            int paginasDocumento)
        {
            if (reservation.WarnNumeroCarpetaDesde <= 0 || reservation.NewFolder < reservation.WarnNumeroCarpetaDesde)
            {
                return;
            }

            _logger.LogWarning(
                "Storage folder rotation warning: folder number near limit requestId={RequestId} usuarioId={UsuarioId} nombreGabinete={NombreGabinete} disco={Disco} carpetaActual={CarpetaActual} carpetaNueva={CarpetaNueva} numPagCarpActual={NumPagCarpActual} paginasDocumento={PaginasDocumento} maxPaginasPorCarpeta={MaxPaginasPorCarpeta} maxNumeroCarpeta={MaxNumeroCarpeta} warnNumeroCarpetaDesde={WarnNumeroCarpetaDesde}",
                context.RequestId,
                context.UsuarioId,
                context.NombreGabinete,
                systemRow.Disco,
                reservation.PreviousFolder,
                reservation.NewFolder,
                reservation.PreviousFolderPages,
                paginasDocumento,
                reservation.MaxPaginasPorCarpeta,
                reservation.MaxNumeroCarpeta,
                reservation.WarnNumeroCarpetaDesde);
        }
    }
}


