using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Disk;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.GabineteMetadata;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Descriptors;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction
{
    public sealed class StorageTransactionCoordinator : IStorageTransactionCoordinator
    {
        private static readonly HashSet<string> GabineteBaseColumns = new(StringComparer.OrdinalIgnoreCase)
        {
            "ID", "DISC", "PAG", "DBT", "IDEX", "USER", "DATE1", "TIME1"
        };
        private const int MaxAnexoRespuestaNombreArchivoLength = 120;

        private readonly MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? _processingAdmission;
        private readonly IDbConnectionFactory _dbConnectionFactory;
        private readonly IStorageIdentityAllocator _identityAllocator;
        private readonly IStorageDiskQuotaRepository _storageDiskQuotaRepository;
        private readonly IGabineteStorageRepository? _gabineteStorageRepository;
        private readonly IStorageGabineteMetadataRepository? _gabineteMetadataRepository;
        private readonly IStorageDescriptorResolver? _descriptorResolver;
        private readonly IInventarioDocumentalBuilder? _inventarioBuilder;
        private readonly IInventarioDocumentalRepository? _inventarioRepository;
        private readonly IStorageNamingService? _namingService;
        private readonly IExpedienteUnidadLegacyService? _expedienteUnidadLegacyService;
        private readonly IWorkflowStorageLogService? _workflowStorageLogService;
        private readonly IStoragePhysicalPathService? _storagePhysicalPathService;
        private readonly IStorageExtensionResolver? _extensionResolver;
        private readonly IExpedienteRepository? _expedienteRepository;
        private readonly IIndiceElectronicoCalculator? _indiceElectronicoCalculator;
        private readonly IIndiceElectronicoBuilder? _indiceElectronicoBuilder;
        private readonly IIndiceElectronicoRepository? _indiceElectronicoRepository;
        private readonly IRespuestaRadicadoAnexoWriteRepository? _respuestaRadicadoAnexoWriteRepository;
        private readonly IStorageAnexoRespuestaValidator? _anexoRespuestaValidator;
        private readonly IStorageAnexoRespuestaErrorFactory? _anexoRespuestaErrorFactory;
        private readonly IStorageAnexoRespuestaMutationReportBuilder? _anexoRespuestaMutationReportBuilder;
        private readonly ILogger<StorageTransactionCoordinator> _logger;

        public StorageTransactionCoordinator(
            IDbConnectionFactory dbConnectionFactory,
            IStorageIdentityAllocator identityAllocator,
            IStorageDiskQuotaRepository storageDiskQuotaRepository,
            ILogger<StorageTransactionCoordinator> logger,
            IGabineteStorageRepository? gabineteStorageRepository = null,
            IStorageGabineteMetadataRepository? gabineteMetadataRepository = null,
            IStorageDescriptorResolver? descriptorResolver = null,
            IWorkflowStorageLogService? workflowStorageLogService = null,
            IInventarioDocumentalBuilder? inventarioBuilder = null,
            IInventarioDocumentalRepository? inventarioRepository = null,
            IStorageNamingService? namingService = null,
            IExpedienteUnidadLegacyService? expedienteUnidadLegacyService = null,
            IStoragePhysicalPathService? storagePhysicalPathService = null,
            IStorageExtensionResolver? extensionResolver = null,
            IExpedienteRepository? expedienteRepository = null,
            IIndiceElectronicoCalculator? indiceElectronicoCalculator = null,
            IIndiceElectronicoBuilder? indiceElectronicoBuilder = null,
            IIndiceElectronicoRepository? indiceElectronicoRepository = null,
            IRespuestaRadicadoAnexoWriteRepository? respuestaRadicadoAnexoWriteRepository = null,
            IStorageAnexoRespuestaValidator? anexoRespuestaValidator = null,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory = null,
            IStorageAnexoRespuestaMutationReportBuilder? anexoRespuestaMutationReportBuilder = null,
            MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? processingAdmission = null)
        {
            _processingAdmission = processingAdmission;
            _dbConnectionFactory = dbConnectionFactory;
            _identityAllocator = identityAllocator;
            _storageDiskQuotaRepository = storageDiskQuotaRepository;
            _logger = logger;
            _gabineteStorageRepository = gabineteStorageRepository;
            _gabineteMetadataRepository = gabineteMetadataRepository;
            _descriptorResolver = descriptorResolver;
            _inventarioBuilder = inventarioBuilder;
            _inventarioRepository = inventarioRepository;
            _namingService = namingService;
            _expedienteUnidadLegacyService = expedienteUnidadLegacyService;
            _workflowStorageLogService = workflowStorageLogService;
            _storagePhysicalPathService = storagePhysicalPathService;
            _extensionResolver = extensionResolver;
            _expedienteRepository = expedienteRepository;
            _indiceElectronicoCalculator = indiceElectronicoCalculator;
            _indiceElectronicoBuilder = indiceElectronicoBuilder;
            _indiceElectronicoRepository = indiceElectronicoRepository;
            _respuestaRadicadoAnexoWriteRepository = respuestaRadicadoAnexoWriteRepository;
            _anexoRespuestaValidator = anexoRespuestaValidator;
            _anexoRespuestaErrorFactory = anexoRespuestaErrorFactory;
            _anexoRespuestaMutationReportBuilder = anexoRespuestaMutationReportBuilder;
        }

        /// <summary>Coordina la persistencia documental en la transacción y conserva el fallo primario si el rollback también falla.</summary>
        /// <param name="context">Contexto y comando de almacenamiento.</param>
        /// <param name="reservation">Identidad ya reservada para el documento.</param>
        /// <returns>Resultado de las mutaciones confirmadas.</returns>
        public async Task<StorageTransactionResult> ExecuteAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (reservation == null)
            {
                throw new ArgumentNullException(nameof(reservation));
            }

            if (context.Command == null)
            {
                throw new StorageTransactionException("No existe comando de almacenamiento en el contexto");
            }

            if (reservation.Identity.IdAlmacen <= 0)
            {
                throw new StorageTransactionException("La reserva de identidad no contiene un idAlmacen valido");
            }

            var stopwatch = Stopwatch.StartNew();
            IDbConnection? connection = null;
            IDbTransaction? transaction = null;

            var diskUsageUpdated = true;
            var workflowLogInserted = false;
            long? idRegistroProduccion = null;
            long? idIndiceElectronico = null;
            StorageAnexoRespuestaMutationReport? anexoRespuestaMutationReport = null;
            ExpedienteUnidadLegacyResult? expedienteUnidadResult = null;
            var perfContext = BuildPerfContext(context).WithStorageIdentity(
                reservation.Identity.IdAlmacen,
                reservation.Identity.Disco,
                reservation.Identity.Carpeta);

            try
            {
                connection = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.openConnection",
                    perfContext,
                    () => _dbConnectionFactory.GetOpenConnectionAsync(context.DefaultDbAlias));
                if (connection.State != ConnectionState.Open)
                {
                    throw new StorageTransactionException("No se pudo abrir la conexion para StorageTransactionCoordinator");
                }

                transaction = StorageStageTimer.Measure(
                    _logger,
                    "transaction.begin",
                    perfContext,
                    () => connection.BeginTransaction(IsolationLevel.Serializable));

                _logger.LogInformation(
                    "Inicio fase transaccional requestId={RequestId} alias={Alias} usuarioId={UsuarioId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.DefaultDbAlias,
                    context.UsuarioId,
                    context.NombreGabinete);

                _logger.LogInformation(
                    "Transaccion documental inicia con identidad reservada requestId={RequestId} idAlmacen={IdAlmacen} disco={Disco} carpeta={Carpeta}",
                    context.RequestId,
                    reservation.Identity.IdAlmacen,
                    reservation.Identity.Disco,
                    reservation.Identity.Carpeta);

                if (_descriptorResolver != null)
                {
                    context.ResolvedDescriptors = await StorageStageTimer.MeasureAsync(
                        _logger,
                        "transaction.resolveDescriptors",
                        perfContext,
                        () => _descriptorResolver.ResolveAsync(context, connection, transaction));
                }

                await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.insertGabinete",
                    perfContext,
                    () => InsertGabineteDinamicoAsync(context, reservation, connection, transaction));

                idRegistroProduccion = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.insertInventario",
                    perfContext,
                    () => TryInsertInventarioAsync(context, reservation, connection, transaction));
                expedienteUnidadResult = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.expedienteUnidad",
                    perfContext,
                    () => TryExecuteExpedienteUnidadLegacyAsync(context, connection, transaction));
                await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.updateGabineteMetadata",
                    perfContext,
                    () => TryUpdateGabineteMetadataAsync(
                        context,
                        reservation,
                        idRegistroProduccion,
                        connection,
                        transaction));
                await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.ensureTipoDocumento",
                    perfContext,
                    () => EnsureTipoDocumentoDescriptorFromGabineteAsync(
                        context,
                        reservation,
                        connection,
                        transaction));
                idIndiceElectronico = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.indiceElectronico",
                    perfContext,
                    () => TryInsertIndiceElectronicoAsync(
                        context,
                        reservation,
                        idRegistroProduccion,
                        connection,
                        transaction));
                workflowLogInserted = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.workflowLog",
                    perfContext,
                    () => TryInsertWorkflowLogAsync(context, reservation, connection, transaction));
                anexoRespuestaMutationReport = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "transaction.anexoRespuesta",
                    perfContext,
                    () => RegistrarAnexoDeRespuestaAsync(context, reservation, connection, transaction));

                if (_processingAdmission != null)
                    await _processingAdmission.EnlistAsync(context, connection, transaction);

                StorageStageTimer.Measure(
                    _logger,
                    "transaction.commit",
                    perfContext,
                    transaction.Commit);
                stopwatch.Stop();

                _logger.LogInformation(
                    "Fin fase transaccional requestId={RequestId} idAlmacen={IdAlmacen} idRegistroProduccion={IdRegistroProduccion} idIndiceElectronico={IdIndiceElectronico} anexoRelationCreated={AnexoRelationCreated} duracionMs={DuracionMs}",
                    context.RequestId,
                    reservation.Identity.IdAlmacen,
                    idRegistroProduccion,
                    idIndiceElectronico,
                    anexoRespuestaMutationReport?.AnexoRespuestaCreated ?? false,
                    stopwatch.ElapsedMilliseconds);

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
                    ExpedienteUnidadResult = expedienteUnidadResult,
                    AnexoRespuestaMutationReport = anexoRespuestaMutationReport
                };
            }
            catch (Exception ex)
            {
                try
                {
                    if (transaction != null)
                    {
                        StorageStageTimer.Measure(
                            _logger,
                            "transaction.rollback",
                            perfContext,
                            transaction.Rollback);
                        RegistrarRollbackDeAnexo(context, reservation, ex, anexoRespuestaMutationReport, stopwatch.ElapsedMilliseconds);
                    }
                }
                catch (Exception rollbackEx)
                {
                    ex.Data["StorageRollbackSecondary"] = rollbackEx;
                    _logger.LogWarning(
                        "Rollback fallo requestId={RequestId}",
                        context.RequestId);
                }

                _logger.LogError(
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
                stopwatch.Stop();
                _logger.LogInformation(
                    "StoragePerf requestId={RequestId} stage={Stage} durationMs={DurationMs} nombreGabinete={NombreGabinete} usuarioId={UsuarioId} idAlmacen={IdAlmacen} idExpediente={IdExpediente} disco={Disco} carpeta={Carpeta}",
                    perfContext.RequestId,
                    "transaction.total",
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

        /// <summary>Valida y registra la relación del anexo dentro de la transacción documental.</summary>
        /// <param name="context">Contexto con el comando de anexo opcional.</param>
        /// <param name="reservation">Identidad reservada del documento.</param>
        /// <param name="connection">Conexión abierta de la transacción documental.</param>
        /// <param name="transaction">Transacción usada por el documento y su relación.</param>
        /// <returns>Reporte de la relación registrada o null si no se solicitó anexo.</returns>
        private async Task<StorageAnexoRespuestaMutationReport?> RegistrarAnexoDeRespuestaAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var anexoRespuesta = context.Command?.StorageAnexoRespuesta;
            if (anexoRespuesta == null)
            {
                return null;
            }

            var anexoStopwatch = Stopwatch.StartNew();
            var idAlmacen = reservation.Identity.IdAlmacen;
            var nombreArchivo = ResolverNombreDeArchivoDelAnexo(context);
            var nombreArchivoOriginal = anexoRespuesta.NombreArchivo?.Trim();
            if (!string.IsNullOrWhiteSpace(nombreArchivoOriginal)
                && nombreArchivoOriginal.Length > MaxAnexoRespuestaNombreArchivoLength)
            {
                _logger.LogWarning(
                    "anexo respuesta nombreArchivo truncado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} originalLength={OriginalLength} persistedLength={PersistedLength} mutationStep={MutationStep}",
                    context.RequestId,
                    idAlmacen,
                    context.NombreGabinete,
                    anexoRespuesta.IdRespuestaRadicado,
                    nombreArchivoOriginal.Length,
                    nombreArchivo.Length,
                    "filename_truncated");
            }

            _logger.LogInformation(
                "anexo respuesta detectado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} usuarioId={UsuarioId} mutationStep={MutationStep}",
                context.RequestId,
                idAlmacen,
                context.NombreGabinete,
                anexoRespuesta.IdRespuestaRadicado,
                context.UsuarioId,
                "detected");

            if (_respuestaRadicadoAnexoWriteRepository == null
                || _anexoRespuestaValidator == null
                || _anexoRespuestaErrorFactory == null
                || _anexoRespuestaMutationReportBuilder == null)
            {
                throw CrearFalloDeAnexo(
                    StorageAnexoRespuestaErrorCatalog.Unexpected,
                    "dependencies",
                    "Dependencias de anexo respuesta no configuradas");
            }

            var validationErrors = _anexoRespuestaValidator.ValidatePayload(
                anexoRespuesta,
                idAlmacen,
                context.NombreGabinete,
                nombreArchivo);
            if (validationErrors.Count > 0)
            {
                var detail = string.Join(" | ", validationErrors.Select(x => x.Message));
                _logger.LogWarning(
                    "anexo respuesta validacion fallo requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} errorCode={ErrorCode} detail={Detail} mutationStep={MutationStep}",
                    context.RequestId,
                    idAlmacen,
                    context.NombreGabinete,
                    anexoRespuesta.IdRespuestaRadicado,
                    StorageAnexoRespuestaErrorCatalog.Invalid,
                    detail,
                    "payload_validation");
                throw CrearFalloDeAnexo(StorageAnexoRespuestaErrorCatalog.Invalid, "payload_validation", detail);
            }

            var sourceColumns = await _respuestaRadicadoAnexoWriteRepository.ValidateSourceOfTruthAsync(connection, transaction);
            var sourceErrors = _anexoRespuestaValidator.ValidateSourceOfTruth(sourceColumns);
            if (sourceErrors.Count > 0)
            {
                var detail = string.Join(" | ", sourceErrors.Select(x => x.Message));
                _logger.LogWarning(
                    "anexo respuesta source-of-truth mismatch requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} errorCode={ErrorCode} detail={Detail} mutationStep={MutationStep}",
                    context.RequestId,
                    idAlmacen,
                    context.NombreGabinete,
                    anexoRespuesta.IdRespuestaRadicado,
                    StorageAnexoRespuestaErrorCatalog.Invalid,
                    detail,
                    "source_of_truth_validation");
                throw CrearFalloDeAnexo(StorageAnexoRespuestaErrorCatalog.Invalid, "source_of_truth_validation", detail);
            }

            var parent = await _respuestaRadicadoAnexoWriteRepository.ValidateRespuestaRadicadoAsync(
                anexoRespuesta.IdRespuestaRadicado,
                connection,
                transaction);
            var parentError = _anexoRespuestaValidator.ValidateParent(parent);
            if (parentError != null)
            {
                _logger.LogWarning(
                    "anexo respuesta padre invalido requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} errorCode={ErrorCode} mutationStep={MutationStep}",
                    context.RequestId,
                    idAlmacen,
                    context.NombreGabinete,
                    anexoRespuesta.IdRespuestaRadicado,
                    parentError.Code,
                    "parent_validation");
                throw CrearFalloDeAnexo(parentError.Code, "parent_validation", parentError.Message);
            }

            _logger.LogInformation(
                "anexo respuesta validacion OK requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} usuarioId={UsuarioId} mutationStep={MutationStep}",
                context.RequestId,
                idAlmacen,
                context.NombreGabinete,
                anexoRespuesta.IdRespuestaRadicado,
                context.UsuarioId,
                "validation_ok");

            var existing = await _respuestaRadicadoAnexoWriteRepository.ExistsAnexoRespuestaAsync(
                anexoRespuesta.IdRespuestaRadicado,
                idAlmacen,
                context.NombreGabinete,
                connection,
                transaction);
            if (existing != null)
            {
                var duplicateReport = _anexoRespuestaMutationReportBuilder.Build(
                    context.RequestId,
                    existing.IdAnexoRespuesta,
                    anexoRespuesta.IdRespuestaRadicado,
                    idAlmacen,
                    context.NombreGabinete,
                    nombreArchivo,
                    rowsAffected: 0,
                    anexoRespuestaCreated: false,
                    rollbackExecuted: false,
                    duplicateDetected: true,
                    mutationStep: "duplicate",
                    durationMs: anexoStopwatch.ElapsedMilliseconds);

                _logger.LogWarning(
                    "anexo respuesta duplicado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} duplicateId={DuplicateId} anexoRelationDuplicated={AnexoRelationDuplicated} durationMs={DurationMs} mutationStep={MutationStep}",
                    duplicateReport.RequestId,
                    duplicateReport.IdAlmacen,
                    duplicateReport.NombreGabinete,
                    duplicateReport.IdRespuestaRadicado,
                    existing.IdAnexoRespuesta,
                    duplicateReport.DuplicateDetected,
                    duplicateReport.DurationMs,
                    duplicateReport.MutationStep);
                throw CrearFalloDeAnexo(
                    StorageAnexoRespuestaErrorCatalog.Duplicated,
                    "duplicate",
                    "Relacion ya existente para respuesta, almacenamiento y gabinete",
                    duplicateReport);
            }

            _logger.LogInformation(
                "anexo respuesta insert iniciado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} usuarioId={UsuarioId} mutationStep={MutationStep}",
                context.RequestId,
                idAlmacen,
                context.NombreGabinete,
                anexoRespuesta.IdRespuestaRadicado,
                context.UsuarioId,
                "insert_start");

            try
            {
                var idAnexoRespuesta = await _respuestaRadicadoAnexoWriteRepository.InsertAnexoRespuestaAsync(
                    anexoRespuesta.IdRespuestaRadicado,
                    idAlmacen,
                    context.NombreGabinete,
                    nombreArchivo,
                    connection,
                    transaction,
                    context.Usuario);
                var report = _anexoRespuestaMutationReportBuilder.Build(
                    context.RequestId,
                    idAnexoRespuesta,
                    anexoRespuesta.IdRespuestaRadicado,
                    idAlmacen,
                    context.NombreGabinete,
                    nombreArchivo,
                    rowsAffected: idAnexoRespuesta > 0 ? 1 : 0,
                    anexoRespuestaCreated: idAnexoRespuesta > 0,
                    rollbackExecuted: false,
                    duplicateDetected: false,
                    mutationStep: "insert_completed",
                    durationMs: anexoStopwatch.ElapsedMilliseconds);

                if (!report.AnexoRespuestaCreated)
                {
                    throw CrearFalloDeAnexo(
                        StorageAnexoRespuestaErrorCatalog.InsertFailed,
                        "insert",
                        "Insert no retorno id_anexo_respuesta valido",
                        report);
                }

                _logger.LogInformation(
                    "anexo respuesta insert completado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} rowsAffected={RowsAffected} anexoRelationCreated={AnexoRelationCreated} durationMs={DurationMs} mutationStep={MutationStep}",
                    report.RequestId,
                    report.IdAlmacen,
                    report.NombreGabinete,
                    report.IdRespuestaRadicado,
                    report.RowsAffected,
                    report.AnexoRespuestaCreated,
                    report.DurationMs,
                    report.MutationStep);

                return report;
            }
            catch (StorageTransactionException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var errorCode = EsFalloDeClaveForanea(ex)
                    ? StorageAnexoRespuestaErrorCatalog.FkInvalid
                    : StorageAnexoRespuestaErrorCatalog.InsertFailed;

                _logger.LogError(
                    "anexo respuesta insert fallo requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} errorCode={ErrorCode} durationMs={DurationMs} mutationStep={MutationStep}",
                    context.RequestId,
                    idAlmacen,
                    context.NombreGabinete,
                    anexoRespuesta.IdRespuestaRadicado,
                    errorCode,
                    anexoStopwatch.ElapsedMilliseconds,
                    "insert_failed");
                throw CrearFalloDeAnexo(errorCode, "insert", innerException: ex);
            }
        }

        /// <summary>Normaliza el nombre de archivo que se guardará en la relación de anexo.</summary>
        /// <param name="context">Contexto que contiene el nombre enviado en el comando de anexo.</param>
        /// <returns>Nombre recortado a la longitud de almacenamiento.</returns>
        /// <exception cref="StorageTransactionException">Falta el nombre de archivo del anexo.</exception>
        private static string ResolverNombreDeArchivoDelAnexo(StorageContext context)
        {
            var requestName = context.Command?.StorageAnexoRespuesta?.NombreArchivo;
            if (!string.IsNullOrWhiteSpace(requestName))
            {
                var normalized = requestName.Trim();
                return normalized.Length <= MaxAnexoRespuestaNombreArchivoLength
                    ? normalized
                    : normalized.Substring(0, MaxAnexoRespuestaNombreArchivoLength);
            }

            throw CrearFalloDeAnexo(
                StorageAnexoRespuestaErrorCatalog.Invalid,
                "payload_validation",
                "AnexoRespuesta.NombreArchivo es requerido y debe venir desde el frontend");
        }

        /// <summary>Registra la reversión de un anexo con identificadores y códigos controlados.</summary>
        /// <param name="context">Contexto del almacenamiento y su identificador de correlación.</param>
        /// <param name="reservation">Identidad del documento reservado.</param>
        /// <param name="exception">Fallo principal consultado solo para resolver el código.</param>
        /// <param name="report">Reporte disponible de la mutación.</param>
        /// <param name="durationMs">Tiempo transcurrido de la transacción en milisegundos.</param>
        private void RegistrarRollbackDeAnexo(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            Exception exception,
            StorageAnexoRespuestaMutationReport? report,
            long durationMs)
        {
            var errorCode = ResolveAnexoRespuestaErrorCode(exception);
            if (string.IsNullOrWhiteSpace(errorCode))
            {
                return;
            }

            _logger.LogError(
                "anexo respuesta rollback ejecutado requestId={RequestId} idAlmacen={IdAlmacen} nombreGabinete={NombreGabinete} idRespuestaRadicado={IdRespuestaRadicado} errorCode={ErrorCode} rollbackExecuted={RollbackExecuted} anexoRelationCreated={AnexoRelationCreated} anexoRelationDuplicated={AnexoRelationDuplicated} durationMs={DurationMs} mutationStep={MutationStep}",
                context.RequestId,
                reservation.Identity.IdAlmacen,
                context.NombreGabinete,
                context.Command?.StorageAnexoRespuesta?.IdRespuestaRadicado,
                errorCode,
                true,
                report?.AnexoRespuestaCreated ?? false,
                report?.DuplicateDetected ?? false,
                durationMs,
                "rollback");
        }

        /// <summary>Crea un fallo de anexo con detalle controlado y mantiene la causa del proveedor solo en memoria.</summary>
        /// <param name="code">Código público estable del catálogo de anexos.</param>
        /// <param name="etapa">Etapa conocida del almacenamiento del anexo.</param>
        /// <param name="detail">Detalle controlado producido por las validaciones del almacenamiento.</param>
        /// <param name="report">Reporte opcional de mutación.</param>
        /// <param name="innerException">Causa interna del proveedor, cuando está disponible.</param>
        /// <returns>Excepción transaccional con el código y etapa del anexo.</returns>
        private static StorageTransactionException CrearFalloDeAnexo(
            string code,
            string etapa,
            string? detail = null,
            StorageAnexoRespuestaMutationReport? report = null,
            Exception? innerException = null)
        {
            var descriptor = StorageAnexoRespuestaErrorCatalog.Resolve(code);
            var sanitizedDetail = StorageErrorResponseFactory.Sanitize(detail);
            var message = string.IsNullOrWhiteSpace(sanitizedDetail)
                ? descriptor.TechnicalMessage
                : sanitizedDetail.StartsWith(descriptor.TechnicalMessage, StringComparison.OrdinalIgnoreCase)
                    ? sanitizedDetail
                    : $"{descriptor.TechnicalMessage}: {sanitizedDetail}";
            var exception = innerException == null
                ? new StorageTransactionException(message)
                : new StorageTransactionException(message, innerException);
            exception.Data["StorageAnexoRespuestaErrorCode"] = code;
            exception.Data["StorageAnexoRespuestaStage"] = etapa;
            exception.Data["StorageAnexoRespuestaSafeDetail"] = sanitizedDetail;
            if (report != null)
            {
                exception.Data["StorageAnexoRespuestaMutationReport"] = report;
            }

            return exception;
        }

        private static string? ResolveAnexoRespuestaErrorCode(Exception exception)
        {
            var current = exception;
            while (current != null)
            {
                var code = current.Data["StorageAnexoRespuestaErrorCode"]?.ToString();
                if (!string.IsNullOrWhiteSpace(code))
                {
                    return code;
                }

                current = current.InnerException;
            }

            return null;
        }

        /// <summary>Reconoce la restricción de clave foránea y conserva la clasificación histórica del anexo.</summary>
        /// <param name="exception">Fallo de persistencia que se inspecciona en memoria.</param>
        /// <returns>True cuando la causa coincide con una restricción reconocida.</returns>
        private static bool EsFalloDeClaveForanea(Exception exception)
        {
            for (Exception? causa = exception; causa != null; causa = causa.InnerException)
            {
                if (StorageErrorResponseFactory.KnownCause(causa).Code == "MYSQL_1452"
                    || causa.Message.Contains("foreign key", StringComparison.OrdinalIgnoreCase)
                    || causa.Message.Contains("constraint", StringComparison.OrdinalIgnoreCase)
                    || causa.Message.Contains("1452", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private async Task InsertGabineteDinamicoAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (_gabineteStorageRepository == null)
            {
                throw new StorageTransactionException("Dependencias de gabinete no configuradas");
            }

            var estadoNormal = await ResolveEstadoNormalAsync(context);
            var paginas = ResolveNumeroPaginasDocumento(context);
            var now = DateTime.Now;

            var model = new GabineteInsertModel
            {
                NombreGabinete = context.NombreGabinete,
                IdAlmacen = reservation.Identity.IdAlmacen,
                Disco = reservation.Identity.Disco,
                Paginas = paginas,
                TipoDocumento = estadoNormal,
                Carpeta = reservation.Identity.Carpeta,
                Usuario = ResolveUsuarioGabinete(context),
                Fecha = now.Date,
                Hora = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                CamposDinamicos = BuildCamposDinamicosGabinete(context)
            };

            _logger.LogInformation(
                "gabinete dinamico insert iniciado requestId={RequestId} gabinete={Gabinete} idAlmacen={IdAlmacen} columnasDinamicas={ColumnasDinamicas}",
                context.RequestId,
                context.NombreGabinete,
                model.IdAlmacen,
                model.CamposDinamicos.Count);

            await _gabineteStorageRepository.InsertAsync(model, connection, transaction);

            _logger.LogInformation(
                "gabinete dinamico insert OK requestId={RequestId} gabinete={Gabinete} idAlmacen={IdAlmacen}",
                context.RequestId,
                context.NombreGabinete,
                model.IdAlmacen);
        }

        private async Task<int> ResolveEstadoNormalAsync(StorageContext context)
        {
            if (context.ExtensionClassification != null && context.ExtensionClassification.EstadoNormal != 0)
            {
                return context.ExtensionClassification.EstadoNormal;
            }

            var extension = context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension;
            if (!string.IsNullOrWhiteSpace(extension) && _extensionResolver != null)
            {
                var classification = await _extensionResolver.ResolveByExtensionAsync(extension, context.DefaultDbAlias);
                context.ExtensionClassification = classification;
                return classification.EstadoNormal;
            }

            if (context.Command?.StorageTrd?.IdTipoDocumento is int legacyTrdTipo && legacyTrdTipo > 0)
            {
                _logger.LogWarning(
                    "DBT fallback a TRD requestId={RequestId} idTipoDocumento={IdTipoDocumento} motivo=ExtensionClassificationNoDisponible",
                    context.RequestId,
                    legacyTrdTipo);
                return legacyTrdTipo;
            }

            throw new StorageTransactionException("No fue posible resolver DBT (ESTADO_NORMAL) para insercion de gabinete");
        }

        private static string ResolveUsuarioGabinete(StorageContext context)
        {
            if (!string.IsNullOrWhiteSpace(context.Usuario))
            {
                return context.Usuario.Trim();
            }

            return context.UsuarioId.ToString(CultureInfo.InvariantCulture);
        }

        private static Dictionary<string, object?> BuildCamposDinamicosGabinete(StorageContext context)
        {
            var source = context.StorageEffectiveCamposIndexacion.Count > 0
                ? context.StorageEffectiveCamposIndexacion
                : context.Command?.StorageCamposIndexacion ?? Array.Empty<StorageIndexFieldInputModel>();

            var map = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var campo in source)
            {
                if (string.IsNullOrWhiteSpace(campo.NombreCampo))
                {
                    continue;
                }

                var key = campo.NombreCampo.Trim();
                if (GabineteBaseColumns.Contains(key))
                {
                    continue;
                }

                var value = string.IsNullOrWhiteSpace(campo.Valor)
                    ? null
                    : campo.Valor.Trim();

                map[key] = value;
            }

            return map;
        }

        private async Task TryUpdateGabineteMetadataAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            long? idRegistroProduccionDocumental,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (_gabineteStorageRepository == null)
            {
                return;
            }

            var command = context.Command;
            if (command == null)
            {
                return;
            }

            var trd = command.StorageTrd;
            var expediente = command.StorageExpediente;
            var descriptors = context.ResolvedDescriptors;
            var allowedColumns = await GetAllowedGabineteColumnsAsync(context.NombreGabinete, context.DefaultDbAlias);

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

            AddIfAllowed(values, allowedColumns, "ID_AREA", trd?.IdArea);
            AddIfAllowed(values, allowedColumns, "ID_SERIE", trd?.IdSerie);
            AddIfAllowed(values, allowedColumns, "ID_SUB_SERIE", trd?.IdSubSerie);
            AddIfAllowed(values, allowedColumns, "ID_TIPODOCUMENTO", trd?.IdTipoDocumento);
            AddIfAllowed(values, allowedColumns, "ID_USUARIO_GESTION", command.StorageInventario?.IdUsuarioGestion);
            AddIfAllowed(values, allowedColumns, "ID_EXPEDIENTE", expediente?.IdExpediente);
            AddIfAllowed(values, allowedColumns, "ID_TIPO_EXPEDIENTE", expediente?.IdTipoExpediente);
            AddIfAllowed(values, allowedColumns, "ID_UNIDAD_CONSERVACION", expediente?.IdUnidadConservacion);
            AddIfAllowed(values, allowedColumns, "ID_TIPO_UNIDAD_CONSERVACION", expediente?.IdTipoUnidadConservacion);
            AddIfAllowed(values, allowedColumns, "ID_CLASE_DOCUMENTO", expediente?.IdClaseDocumento);
            AddIfAllowed(values, allowedColumns, "ID_TIPO_UNIDAD_DOCUMENTAL", ResolveTipoUnidadDocumental(context));
            AddIfAllowed(values, allowedColumns, "NOMBRESERIE", descriptors?.NombreSerie ?? trd?.NombreSerie);
            AddIfAllowed(values, allowedColumns, "NOMBRESUBSERIE", descriptors?.NombreSubSerie ?? trd?.NombreSubSerie);
            AddIfAllowed(values, allowedColumns, "TIPODOCUMENTO", descriptors?.TipoDocumento ?? trd?.NombreTipoDocumento);
            AddIfAllowed(values, allowedColumns, "EXPEDIENTE", descriptors?.NombreExpediente ?? expediente?.NombreExpediente);
            AddIfAllowed(values, allowedColumns, "UNIDADCONSERVA", descriptors?.UnidadConserva ?? expediente?.NombreUnidadConservacion);
            AddIfAllowed(values, allowedColumns, "CLASEDOCUMENTO", descriptors?.ClaseDocumento ?? expediente?.ClaseDocumento);

            if (idRegistroProduccionDocumental.HasValue && idRegistroProduccionDocumental.Value > 0 && idRegistroProduccionDocumental.Value <= int.MaxValue)
            {
                AddIfAllowed(values, allowedColumns, "ID_INVENTARIO_DOCUMENTAL", (int)idRegistroProduccionDocumental.Value);
            }

            if (values.Count == 0)
            {
                _logger.LogInformation(
                    "gabinete metadata update omitido requestId={RequestId} gabinete={Gabinete} motivo=NoColumnasCompatibles",
                    context.RequestId,
                    context.NombreGabinete);
                return;
            }

            var rows = await _gabineteStorageRepository.UpdateByIdAsync(
                context.NombreGabinete,
                reservation.Identity.IdAlmacen,
                values,
                connection,
                transaction);

            _logger.LogInformation(
                "gabinete metadata update ejecutado requestId={RequestId} gabinete={Gabinete} idAlmacen={IdAlmacen} columnas={Columnas} rows={Rows}",
                context.RequestId,
                context.NombreGabinete,
                reservation.Identity.IdAlmacen,
                values.Count,
                rows);
        }

        private async Task<HashSet<string>?> GetAllowedGabineteColumnsAsync(string nombreGabinete, string alias)
        {
            if (_gabineteMetadataRepository == null)
            {
                return null;
            }

            var columns = await _gabineteMetadataRepository.GetPhysicalColumnsAsync(nombreGabinete, alias);
            return columns
                .Select(c => c.ColumnName)
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private static void AddIfAllowed(
            Dictionary<string, object?> values,
            HashSet<string>? allowedColumns,
            string column,
            object? value)
        {
            if (value == null)
            {
                return;
            }

            if (value is string text && string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            if (allowedColumns != null && !allowedColumns.Contains(column))
            {
                return;
            }

            values[column] = value;
        }

        private async Task EnsureTipoDocumentoDescriptorFromGabineteAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (_gabineteStorageRepository == null)
            {
                return;
            }

            var currentTipo = context.ResolvedDescriptors?.TipoDocumento;
            if (!string.IsNullOrWhiteSpace(currentTipo) &&
                !string.Equals(currentTipo.Trim(), "NA", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var tipoFromGabinete = await _gabineteStorageRepository.GetTipoDocumentoByIdAsync(
                context.NombreGabinete,
                reservation.Identity.IdAlmacen,
                connection,
                transaction);

            if (string.IsNullOrWhiteSpace(tipoFromGabinete))
            {
                var idTipoDocumento = context.Command?.StorageTrd?.IdTipoDocumento;
                if (!idTipoDocumento.HasValue || idTipoDocumento.Value <= 0)
                {
                    return;
                }

                tipoFromGabinete = idTipoDocumento.Value.ToString();
            }

            var source = context.ResolvedDescriptors;
            context.ResolvedDescriptors = new StorageResolvedDescriptorsModel
            {
                NombreArea = source?.NombreArea,
                NombreSerie = source?.NombreSerie,
                NombreSubSerie = source?.NombreSubSerie,
                TipoDocumento = tipoFromGabinete.Trim(),
                NombreExpediente = source?.NombreExpediente,
                ClaseDocumento = source?.ClaseDocumento,
                UnidadConserva = source?.UnidadConserva
            };

            _logger.LogInformation(
                "TipoDocumento homologado desde gabinete requestId={RequestId} idAlmacen={IdAlmacen} tipoDocumento={TipoDocumento}",
                context.RequestId,
                reservation.Identity.IdAlmacen,
                context.ResolvedDescriptors.TipoDocumento);
        }

        private static int? ResolveTipoUnidadDocumental(StorageContext context)
        {
            if (context.ExpedienteUnidadResult?.IdTipoUnidadDocumental > 0)
            {
                return context.ExpedienteUnidadResult.IdTipoUnidadDocumental;
            }

            var expediente = context.Command?.StorageExpediente;
            if (expediente?.IdTipoUnidadDocumental > 0)
            {
                return expediente.IdTipoUnidadDocumental;
            }

            if (expediente?.IdExpediente > 0)
            {
                return 2;
            }

            if (expediente?.IdUnidadConservacion > 0)
            {
                return 1;
            }

            return null;
        }

        private async Task<long?> TryInsertIndiceElectronicoAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            long? idRegistroProduccionDocumental,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            if (!idRegistroProduccionDocumental.HasValue || idRegistroProduccionDocumental.Value <= 0)
            {
                _logger.LogInformation("indice electronico omitido requestId={RequestId} motivo=NoRegistroProduccion", context.RequestId);
                return null;
            }

            if (context.ResolvedOptions?.AplicaUnidadConservacion != true)
            {
                _logger.LogInformation("indice electronico omitido requestId={RequestId} motivo=OpcionNoAplica", context.RequestId);
                return null;
            }

            if (context.ExpedienteUnidadResult?.TieneExpediente != true)
            {
                _logger.LogInformation("indice electronico omitido requestId={RequestId} motivo=NoExpediente", context.RequestId);
                return null;
            }

            var idExpediente = context.Command?.StorageExpediente?.IdExpediente;
            if (!idExpediente.HasValue || idExpediente.Value <= 0)
            {
                _logger.LogInformation("indice electronico omitido requestId={RequestId} motivo=IdExpedienteInvalido", context.RequestId);
                return null;
            }

            if (_expedienteRepository == null || _indiceElectronicoCalculator == null || _indiceElectronicoBuilder == null || _indiceElectronicoRepository == null)
            {
                throw new StorageTransactionException("Dependencias de indice electronico no configuradas");
            }
            if (_namingService == null || _storagePhysicalPathService == null)
            {
                throw new StorageTransactionException("Dependencias de naming/ruta fisica no configuradas para indice electronico");
            }

            var expediente = await StorageStageTimer.MeasureAsync(
                _logger,
                "transaction.lockExpediente",
                BuildPerfContext(context).WithStorageIdentity(
                    reservation.Identity.IdAlmacen,
                    reservation.Identity.Disco,
                    reservation.Identity.Carpeta),
                () => _expedienteRepository.LockExpedienteAsync(
                    idExpediente.Value,
                    connection,
                    transaction));

            if (expediente == null)
            {
                throw new StorageTransactionException("Expediente no existe para indice electronico");
            }

            if (expediente.EstadoExpediente != 1)
            {
                throw new StorageTransactionException("Expediente cerrado o inactivo para indice electronico");
            }

            var numeroFolios = ResolveNumeroFoliosIndice(context);
            var calculation = _indiceElectronicoCalculator.Calculate(expediente, numeroFolios);

            var rows = await _expedienteRepository.UpdateIndiceAsync(
                expediente,
                calculation,
                connection,
                transaction);

            if (rows != 1)
            {
                throw new StorageTransactionException("No se pudo actualizar indice de expediente");
            }

            var extension = context.PhysicalMetadata?.Formato;
            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension;
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".dat";
            }

            var naming = _namingService.Generate(
                reservation.Identity.IdAlmacen,
                extension,
                context.Command?.StorageInventario?.SegundoNombreDocumento);

            var physicalPath = await _storagePhysicalPathService.ResolveAsync(context, reservation.Identity);

            var model = _indiceElectronicoBuilder.Build(
                context,
                idRegistroProduccionDocumental.Value,
                expediente,
                calculation,
                naming,
                physicalPath);

            var id = await _indiceElectronicoRepository.InsertAsync(model, connection, transaction);

            _logger.LogInformation(
                "indice electronico insertado requestId={RequestId} idIndice={IdIndice} idExpediente={IdExpediente} idRegistroProduccion={IdRegistroProduccion}",
                context.RequestId,
                id,
                expediente.IdExpediente,
                idRegistroProduccionDocumental.Value);

            return id;
        }

        private static int ResolveNumeroFoliosIndice(StorageContext context)
        {
            if (context.ExpedienteUnidadResult?.NumeroFolios > 0)
            {
                return context.ExpedienteUnidadResult.NumeroFolios;
            }

            return ResolveNumeroPaginasDocumento(context);
        }

        private async Task<bool> TryInsertWorkflowLogAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation,
            IDbConnection connection,
            IDbTransaction transaction)
        {
            var workflow = context.Command?.StorageWorkflow;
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
                extension = context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension;
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".dat";
            }

            var naming = _namingService.Generate(
                reservation.Identity.IdAlmacen,
                extension,
                context.Command?.StorageInventario?.SegundoNombreDocumento);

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
                extension = context.Command?.StorageDocumentos?.FirstOrDefault()?.Extension;
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                extension = ".dat";
            }

            var naming = _namingService.Generate(
                reservation.Identity.IdAlmacen,
                extension,
                context.Command?.StorageInventario?.SegundoNombreDocumento);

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

            var paginas = command.StorageDocumentos?.Sum(d => d.NumeroPaginas) ?? 0;
            if (paginas <= 0)
            {
                throw new StorageTransactionException("No se puede actualizar disco_detalle sin numero de paginas valido");
            }

            return paginas;
        }

        private static StoragePerfContext BuildPerfContext(StorageContext context)
        {
            return new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdExpediente = context.Command?.StorageExpediente?.IdExpediente
            };
        }
    }
}

