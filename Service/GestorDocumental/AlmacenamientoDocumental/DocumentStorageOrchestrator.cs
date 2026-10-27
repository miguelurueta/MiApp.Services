using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.Collections.Concurrent;
using System.Linq;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Transaction;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private static readonly ConcurrentDictionary<long, SemaphoreSlim> ExpedienteLocks = new();
        private readonly MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? _processingAdmission;
        private readonly ILogger<DocumentStorageOrchestrator> _logger;
        private readonly IStorageValidationPipeline _validationPipeline;
        private readonly IStorageDocumentMetadataAnalyzer _metadataAnalyzer;
        private readonly IStoragePathResolver _pathResolver;
        private readonly ICabinetIndexResolutionPoint _cabinetIndexResolutionPoint;
        private readonly IStorageIdentityReservationCoordinator _identityReservationCoordinator;
        private readonly IStorageTransactionCoordinator _transactionCoordinator;
        private readonly IStoragePhysicalPhaseExecutor _physicalPhaseExecutor;
        private readonly IStorageDbCompensationService _storageDbCompensationService;

        public DocumentStorageOrchestrator(
            ILogger<DocumentStorageOrchestrator> logger,
            IStorageValidationPipeline validationPipeline,
            IStorageDocumentMetadataAnalyzer metadataAnalyzer,
            IStoragePathResolver pathResolver,
            IStorageIdentityReservationCoordinator identityReservationCoordinator,
            IStorageTransactionCoordinator transactionCoordinator,
            IStoragePhysicalPhaseExecutor physicalPhaseExecutor,
            IStorageDbCompensationService storageDbCompensationService)
            : this(
                logger,
                validationPipeline,
                metadataAnalyzer,
                pathResolver,
                NoOpCabinetIndexResolutionPoint.Instance,
                identityReservationCoordinator,
                transactionCoordinator,
                physicalPhaseExecutor,
                storageDbCompensationService)
        {
        }

        public DocumentStorageOrchestrator(
            ILogger<DocumentStorageOrchestrator> logger,
            IStorageValidationPipeline validationPipeline,
            IStorageDocumentMetadataAnalyzer metadataAnalyzer,
            IStoragePathResolver pathResolver,
            ICabinetIndexResolutionPoint cabinetIndexResolutionPoint,
            IStorageIdentityReservationCoordinator identityReservationCoordinator,
            IStorageTransactionCoordinator transactionCoordinator,
            IStoragePhysicalPhaseExecutor physicalPhaseExecutor,
            IStorageDbCompensationService storageDbCompensationService,
            MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? processingAdmission = null)
        {
            _processingAdmission = processingAdmission;
            _logger = logger;
            _validationPipeline = validationPipeline;
            _metadataAnalyzer = metadataAnalyzer;
            _pathResolver = pathResolver;
            _cabinetIndexResolutionPoint = cabinetIndexResolutionPoint;
            _identityReservationCoordinator = identityReservationCoordinator;
            _transactionCoordinator = transactionCoordinator;
            _physicalPhaseExecutor = physicalPhaseExecutor;
            _storageDbCompensationService = storageDbCompensationService;
        }

        public async Task<AlmacenarDocumentoResult> ExecuteAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                throw new ArgumentException("RequestId requerido", nameof(context));
            }

            StorageTransactionResult? transactionResult = null;
            StorageIdentityReservationResult? reservation = null;
            var perfContext = BuildPerfContext(context);
            try
            {
                return await StorageStageTimer.MeasureAsync(
                    _logger,
                    "orchestrator.total",
                    perfContext,
                    async () =>
                    {
                        _logger.LogInformation(
                            "Orchestrator iniciado requestId={RequestId} nombreGabinete={NombreGabinete} usuarioId={UsuarioId}",
                            context.RequestId,
                            context.NombreGabinete,
                            context.UsuarioId);

                        if (ShouldResolveCabinetIndex(context))
                        {
                            await StorageStageTimer.MeasureAsync(
                                _logger,
                                "orchestrator.cabinetIndexResolution",
                                perfContext,
                                () => _cabinetIndexResolutionPoint.ResolveAsync(context));
                        }

                        var validationResult = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "orchestrator.validation",
                            perfContext,
                            () => _validationPipeline.ValidateAsync(context));
                        if (!validationResult.IsValid)
                        {
                            _logger.LogWarning(
                                "Orchestrator detenido por validaciones requestId={RequestId} cantidadErrores={CantidadErrores}",
                                context.RequestId,
                                validationResult.Errors.Count);
                            throw new StorageValidationException(validationResult.Errors);
                        }

                        if (context.Command == null || context.Command.StorageDocumentos == null || context.Command.StorageDocumentos.Count == 0)
                        {
                            throw new StorageValidationException(
                            [
                                new StorageError
                                {
                                    Code = "DOC_REQUIRED",
                                    Message = "Debe existir al menos un documento"
                                }
                            ]);
                        }

                        var archivosOrigen = context.Command.StorageDocumentos
                            .Select(d => _pathResolver.GetTemporaryFilePath(context.RutaTemporalId, d.ArchivoTemporalId))
                            .ToList();

                        context.PhysicalMetadata = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "orchestrator.metadata",
                            perfContext,
                            () => _metadataAnalyzer.AnalyzeAsync(context, archivosOrigen));
                        if (context.PhysicalMetadata == null || context.PhysicalMetadata.NumeroPaginas <= 0)
                        {
                            throw new StoragePhysicalException("No fue posible determinar metadata física del documento");
                        }

                        reservation = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "orchestrator.identityReservation",
                            perfContext,
                            () => _identityReservationCoordinator.ReserveAsync(context));
                        if (reservation.Identity.IdAlmacen <= 0)
                        {
                            throw new StorageTransactionException("No fue posible reservar identidad de almacenamiento");
                        }

                        if (_processingAdmission != null) {
                            try { await _processingAdmission.PrepareAsync(context, reservation); }
                            catch (Exception admissionFailure) {
                                // The identity has already been reserved. Enter the existing compensation catch.
                                throw new StorageTransactionException("No fue posible preparar la admisión documental", admissionFailure);
                            }
                        }

                        var storagePerfContext = perfContext.WithStorageIdentity(
                            reservation.Identity.IdAlmacen,
                            reservation.Identity.Disco,
                            reservation.Identity.Carpeta);

                        var expedienteLock = ResolveExpedienteLock(context);
                        if (expedienteLock != null)
                        {
                            await expedienteLock.WaitAsync();
                        }

                        try
                        {
                            transactionResult = await StorageStageTimer.MeasureAsync(
                                _logger,
                                "orchestrator.transaction",
                                storagePerfContext,
                                () => ExecuteTransactionWithRetryAsync(context, reservation));
                            if (!transactionResult.Success || transactionResult.IdentityReservation.Identity.IdAlmacen <= 0)
                            {
                                throw new StorageTransactionException("No fue posible completar la transaccion documental");
                            }

                            var physicalStatus = await StorageStageTimer.MeasureAsync(
                                _logger,
                                "orchestrator.physical",
                                storagePerfContext,
                                () => _physicalPhaseExecutor.ExecuteAsync(context, transactionResult));
                            if (physicalStatus.Estado != StorageDocumentState.Completed || physicalStatus.IdAlmacen <= 0)
                            {
                                throw new StoragePhysicalException("La fase física no finalizó correctamente");
                            }

                            if (_processingAdmission != null) {
                                try { await _processingAdmission.ConfirmAsync(context); }
                                catch { _logger.LogWarning("StorageProcessing requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode}",
                                    context.RequestId, "confirmation", "Confirm", "STORAGE_PROCESSING_CONFIRMATION_PENDING"); }
                            }

                            _logger.LogInformation(
                                "Orchestrator completado requestId={RequestId} idAlmacen={IdAlmacen} estado={Estado}",
                                context.RequestId,
                                physicalStatus.IdAlmacen,
                                physicalStatus.Estado);

                            return new AlmacenarDocumentoResult
                            {
                                IdAlmacen = physicalStatus.IdAlmacen,
                                IdRegistroProduccionDocumental = transactionResult.IdRegistroProduccionDocumental,
                                NombreArchivoFinal = physicalStatus.NombreArchivoFinal,
                                RequestId = context.RequestId,
                                Estado = physicalStatus.Estado,
                                AnexoRespuestaMutationReport = transactionResult.AnexoRespuestaMutationReport,
                                IndexProviderKey = ResolveIndexProviderKey(context),
                                IndexResolved = context.CabinetIndexResolution != null,
                                IndexSourceTrace = context.CabinetIndexResolution?.SourceTrace,
                                WorkflowLogInserted = transactionResult.WorkflowLogInserted,
                                IdTareaWorkflow = context.Command?.StorageWorkflow?.IdTareaWorkflow,
                                IdRutaWorkflow = context.Command?.StorageWorkflow?.IdRutaWorkflow
                            };
                        }
                        finally
                        {
                            expedienteLock?.Release();
                        }
                    });
            }
            catch (StoragePhysicalException ex) when (transactionResult != null && transactionResult.Success)
            {
                for (Exception? cause = ex; cause is not null; cause = cause.InnerException) {
                    if (cause.Data.Contains("StorageProcessingCancellationBlocked")) {
                        ex.Data["StorageCompensationStatus"] = "Pending";
                        throw; // Preserve document/bytes while durable exclusion is unavailable.
                    }
                }
                var compensationPlan = BuildDbCompensationPlan(context, transactionResult);
                if (_processingAdmission != null) {
                    try { await _processingAdmission.CancelAsync(context); }
                    catch {
                        ex.Data["StorageCompensationStatus"] = "Pending";
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex).Throw();
                    }
                }
                try {
                var compensationResult = await StorageStageTimer.MeasureAsync(
                    _logger,
                    "orchestrator.compensation",
                    perfContext.WithStorageIdentity(
                        transactionResult.IdentityReservation.Identity.IdAlmacen,
                        transactionResult.IdentityReservation.Identity.Disco,
                        transactionResult.IdentityReservation.Identity.Carpeta),
                    () => _storageDbCompensationService.ExecuteAsync(compensationPlan));

                _logger.LogWarning(
                    "Fallo físico post-commit requestId={RequestId} idAlmacen={IdAlmacen} compensationEstado={CompensationEstado} compensationDuracionMs={CompensationDuracionMs}",
                    context.RequestId,
                    transactionResult.IdentityReservation.Identity.IdAlmacen,
                    compensationResult.Estado.ToString().ToUpperInvariant(),
                    compensationResult.DuracionMs);

                ex.Data["StorageCompensationStatus"] = compensationResult.Estado.ToString();
                ex.Data["StorageCompensationError"] = compensationResult.ErrorMessage;
                } catch (Exception secondary) {
                    ex.Data["StorageCompensationStatus"] = "FAILED";
                    ex.Data["StorageCompensationSecondary"] = secondary;
                }
                throw;
            }
            catch (StorageTransactionException ex) when (reservation != null && transactionResult == null)
            {
                var compensationPlan = BuildDbCompensationPlan(context, reservation);
                var storagePerfContext = perfContext.WithStorageIdentity(
                    reservation.Identity.IdAlmacen,
                    reservation.Identity.Disco,
                    reservation.Identity.Carpeta);

                try
                {
                    var compensationResult = await StorageStageTimer.MeasureAsync(
                        _logger,
                        "orchestrator.compensation.transaction",
                        storagePerfContext,
                        () => _storageDbCompensationService.ExecuteAsync(compensationPlan));

                    _logger.LogWarning(
                        "Fallo transaccional post-reserva requestId={RequestId} idAlmacen={IdAlmacen} compensationEstado={CompensationEstado} compensationDuracionMs={CompensationDuracionMs}",
                        context.RequestId,
                        reservation.Identity.IdAlmacen,
                        compensationResult.Estado.ToString().ToUpperInvariant(),
                        compensationResult.DuracionMs);

                    ex.Data["StorageCompensationStatus"] = compensationResult.Estado.ToString();
                    ex.Data["StorageCompensationError"] = compensationResult.ErrorMessage;
                }
                catch (Exception compensationEx)
                {
                    _logger.LogError(
                        "Compensacion fallo para reserva confirmada requestId={RequestId} idAlmacen={IdAlmacen}",
                        context.RequestId,
                        reservation.Identity.IdAlmacen);
                    ex.Data["StorageCompensationStatus"] = "FAILED";
                    ex.Data["StorageCompensationSecondary"] = compensationEx;
                }

                throw;
            }
            catch (StorageException ex)
            {
                _logger.LogError(
                    "Orchestrator fallo controlado requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.NombreGabinete);
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    "Orchestrator fallo no controlado requestId={RequestId} nombreGabinete={NombreGabinete}",
                    context.RequestId,
                    context.NombreGabinete);
                throw new StorageTransactionException("Error general en la orquestación de almacenamiento", ex);
            }
        }

        private static StorageCompensationDbPlan BuildDbCompensationPlan(
            StorageContext context,
            StorageTransactionResult transactionResult)
        {
            var command = context.Command;
            var identity = transactionResult.IdentityReservation.Identity;
            var paginas = ResolveNumeroPaginasCompensacion(context);

            return new StorageCompensationDbPlan
            {
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                NombreGabinete = context.NombreGabinete,
                IdAlmacen = identity.IdAlmacen,
                Disco = identity.Disco,
                NumeroPaginasDocumento = paginas,
                PreviousFolderPages = transactionResult.IdentityReservation.PreviousFolderPages,
                NewFolderPages = transactionResult.IdentityReservation.NewFolderPages,
                IdRegistroProduccionDocumental = transactionResult.IdRegistroProduccionDocumental,
                WorkflowLogInserted = transactionResult.WorkflowLogInserted,
                IdExpediente = command?.StorageExpediente?.IdExpediente,
                IdUnidadConservacion = command?.StorageExpediente?.IdUnidadConservacion,
                ExpedienteUnidadResult = transactionResult.ExpedienteUnidadResult
            };
        }

        private static StorageCompensationDbPlan BuildDbCompensationPlan(
            StorageContext context,
            StorageIdentityReservationResult reservation)
        {
            var command = context.Command;
            var identity = reservation.Identity;
            var paginas = ResolveNumeroPaginasCompensacion(context);

            return new StorageCompensationDbPlan
            {
                RequestId = context.RequestId,
                DefaultDbAlias = context.DefaultDbAlias,
                NombreGabinete = context.NombreGabinete,
                IdAlmacen = identity.IdAlmacen,
                Disco = identity.Disco,
                NumeroPaginasDocumento = paginas,
                PreviousFolderPages = reservation.PreviousFolderPages,
                NewFolderPages = reservation.NewFolderPages,
                IdRegistroProduccionDocumental = null,
                WorkflowLogInserted = false,
                IdExpediente = command?.StorageExpediente?.IdExpediente,
                IdUnidadConservacion = command?.StorageExpediente?.IdUnidadConservacion,
                ExpedienteUnidadResult = null
            };
        }

        private async Task<StorageTransactionResult> ExecuteTransactionWithRetryAsync(
            StorageContext context,
            StorageIdentityReservationResult reservation)
        {
            const int maxAttempts = 3;
            for (var attempt = 1; attempt <= maxAttempts; attempt++)
            {
                try
                {
                    return await _transactionCoordinator.ExecuteAsync(context, reservation);
                }
                catch (StorageTransactionException ex) when (attempt < maxAttempts && IsTransientTransactionError(ex))
                {
                    var delayMs = 100 * attempt;
                    _logger.LogWarning(
                        "Transaccion documental reintentable requestId={RequestId} idAlmacen={IdAlmacen} attempt={Attempt} nextDelayMs={DelayMs}",
                        context.RequestId,
                        reservation.Identity.IdAlmacen,
                        attempt,
                        delayMs);
                    await Task.Delay(delayMs);
                }
            }

            throw new StorageTransactionException("No fue posible completar la transaccion documental despues de reintentos");
        }

        private static bool IsTransientTransactionError(Exception exception)
        {
            var current = exception;
            while (current != null)
            {
                var message = current.Message ?? string.Empty;
                if (message.Contains("Deadlock", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("Lock wait timeout", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("try restarting transaction", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                current = current.InnerException;
            }

            return false;
        }

        private static SemaphoreSlim? ResolveExpedienteLock(StorageContext context)
        {
            var idExpediente = context.Command?.StorageExpediente?.IdExpediente;
            return idExpediente is > 0
                ? ExpedienteLocks.GetOrAdd(idExpediente.Value, _ => new SemaphoreSlim(1, 1))
                : null;
        }

        private static int ResolveNumeroPaginasCompensacion(StorageContext context)
        {
            if (context.PhysicalMetadata?.NumeroPaginas > 0)
            {
                return context.PhysicalMetadata.NumeroPaginas;
            }

            var command = context.Command;
            if (command == null)
            {
                return 1;
            }

            if (command.NumeroPaginasDeclaradas > 0)
            {
                return command.NumeroPaginasDeclaradas;
            }

            var sumPaginas = command.StorageDocumentos?.Sum(d => d.NumeroPaginas) ?? 0;
            return sumPaginas > 0 ? sumPaginas : 1;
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

        private static bool ShouldResolveCabinetIndex(StorageContext context)
        {
            if (context.CabinetIndexResolution != null || context.CabinetIndexProviderContext != null)
            {
                return false;
            }

            var hasSeed = context.StorageCabinetIndexSeed != null
                || context.Command?.StorageCabinetIndexSeed != null;
            if (!hasSeed && context.StorageEffectiveCamposIndexacion.Count > 0)
            {
                return false;
            }

            return hasSeed || (context.Command?.StorageCamposIndexacion?.Count ?? 0) > 0;
        }

        private static string? ResolveIndexProviderKey(StorageContext context)
        {
            return context.Command?.StorageCabinetIndexSeed?.ProviderKey
                ?? context.StorageCabinetIndexSeed?.ProviderKey
                ?? context.CabinetIndexProviderContext?.ProviderKey
                ?? context.CabinetIndexResolution?.SourceModule;
        }

        private sealed class NoOpCabinetIndexResolutionPoint : ICabinetIndexResolutionPoint
        {
            public static readonly NoOpCabinetIndexResolutionPoint Instance = new();

            public Task ResolveAsync(StorageContext context)
            {
                return Task.CompletedTask;
            }
        }
    }
}
