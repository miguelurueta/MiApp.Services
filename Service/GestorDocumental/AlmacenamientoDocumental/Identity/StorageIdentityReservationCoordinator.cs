using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Data;
using System.Diagnostics;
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
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity
{
    public sealed class StorageIdentityReservationCoordinator : IStorageIdentityReservationCoordinator
    {
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageIdentityAllocator _identityAllocator;
        private readonly ILogger<StorageIdentityReservationCoordinator> _logger;

        public StorageIdentityReservationCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageIdentityAllocator identityAllocator,
            ILogger<StorageIdentityReservationCoordinator> logger)
        {
            _dbConnectionFactory = dbConnectionFactory;
            _identityAllocator = identityAllocator;
            _logger = logger;
        }

        public async Task<StorageIdentityReservationResult> ReserveAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (context.Command == null)
            {
                throw new StorageTransactionException("No existe comando de almacenamiento en el contexto");
            }

            IDbConnection? connection = null;
            IDbTransaction? transaction = null;
            var stopwatch = Stopwatch.StartNew();
            var perfContext = new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdExpediente = context.Command?.StorageExpediente?.IdExpediente
            };

            try
            {
                connection = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "identityReservation.openConnection",
                    perfContext,
                    () => _dbConnectionFactory.GetOpenConnectionAsync(context.DefaultDbAlias));
                if (connection.State != ConnectionState.Open)
                {
                    throw new StorageTransactionException("No se pudo abrir la conexion para reservar identidad");
                }

                transaction = StorageStageTimer.Measure(
                    _logger,
                    "identityReservation.begin",
                    perfContext,
                    () => connection.BeginTransaction(IsolationLevel.ReadCommitted));

                var reservation = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "identityReservation.reserve",
                    perfContext,
                    () => _identityAllocator.ReserveAsync(context, connection, transaction));

                var identityPerfContext = perfContext.WithStorageIdentity(
                    reservation.Identity.IdAlmacen,
                    reservation.Identity.Disco,
                    reservation.Identity.Carpeta);
                perfContext = identityPerfContext;

                StorageStageTimer.Measure(
                    _logger,
                    "identityReservation.commit",
                    identityPerfContext,
                    transaction.Commit);

                _logger.LogInformation(
                    "Reserva identidad confirmada requestId={RequestId} idAlmacen={IdAlmacen} disco={Disco} carpeta={Carpeta}",
                    context.RequestId,
                    reservation.Identity.IdAlmacen,
                    reservation.Identity.Disco,
                    reservation.Identity.Carpeta);

                return reservation;
            }
            catch (Exception ex)
            {
                try
                {
                    if (transaction != null)
                    {
                        StorageStageTimer.Measure(
                            _logger,
                            "identityReservation.rollback",
                            perfContext,
                            transaction.Rollback);
                    }
                }
                catch (Exception rollbackEx)
                {
                    _logger.LogWarning(
                        rollbackEx,
                        "Rollback reserva identidad fallo requestId={RequestId}",
                        context.RequestId);
                }

                _logger.LogError(
                    ex,
                    "Reserva identidad fallo requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.NombreGabinete);

                if (ex is StorageTransactionException)
                {
                    throw;
                }

                throw new StorageTransactionException("Error reservando identidad de almacenamiento", ex);
            }
            finally
            {
                stopwatch.Stop();
                _logger.LogInformation(
                    "StoragePerf requestId={RequestId} stage={Stage} durationMs={DurationMs} nombreGabinete={NombreGabinete} usuarioId={UsuarioId} idAlmacen={IdAlmacen} idExpediente={IdExpediente} disco={Disco} carpeta={Carpeta}",
                    perfContext.RequestId,
                    "identityReservation.total",
                    stopwatch.ElapsedMilliseconds,
                    perfContext.NombreGabinete,
                    perfContext.UsuarioId,
                    perfContext.IdAlmacen,
                    perfContext.IdExpediente,
                    perfContext.Disco,
                    perfContext.Carpeta);
                transaction?.Dispose();
                connection?.Dispose();
            }
        }
    }
}
