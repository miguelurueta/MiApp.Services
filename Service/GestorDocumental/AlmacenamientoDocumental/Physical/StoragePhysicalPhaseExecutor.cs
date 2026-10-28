using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System.IO;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Builders;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StoragePhysicalPhaseExecutor : IStoragePhysicalPhaseExecutor
    {
        private readonly MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? _processingAdmission;
        private readonly IStoragePlanBuilder _storagePlanBuilder;
        private readonly IStorageXmlBuilder _storageXmlBuilder;
        private readonly IStorageFileWriter _storageFileWriter;
        private readonly IStorageXmlWriter _storageXmlWriter;
        private readonly IStorageCompensationManager _compensationManager;
        private readonly IExpedienteIndiceXmlService? _expedienteIndiceXmlService;
        private readonly IStorageLargeUploadService? _largeUploadService;
        private readonly ILogger<StoragePhysicalPhaseExecutor> _logger;

        public StoragePhysicalPhaseExecutor(
            IStoragePlanBuilder storagePlanBuilder,
            IStorageXmlBuilder storageXmlBuilder,
            IStorageFileWriter storageFileWriter,
            IStorageXmlWriter storageXmlWriter,
            IStorageCompensationManager compensationManager,
            ILogger<StoragePhysicalPhaseExecutor> logger,
            IExpedienteIndiceXmlService? expedienteIndiceXmlService = null,
            IStorageLargeUploadService? largeUploadService = null,
            MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? processingAdmission = null)
        {
            _processingAdmission = processingAdmission;
            _storagePlanBuilder = storagePlanBuilder;
            _storageXmlBuilder = storageXmlBuilder;
            _storageFileWriter = storageFileWriter;
            _storageXmlWriter = storageXmlWriter;
            _compensationManager = compensationManager;
            _logger = logger;
            _expedienteIndiceXmlService = expedienteIndiceXmlService;
            _largeUploadService = largeUploadService;
        }

        public async Task<StoragePhysicalStatusModel> ExecuteAsync(StorageContext context, StorageTransactionResult transactionResult)
        {
            var compensationPlan = new StorageCompensationPlan();
            var identity = transactionResult.IdentityReservation.Identity;
            var perfContext = new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdAlmacen = identity.IdAlmacen,
                IdExpediente = context.Command?.StorageExpediente?.IdExpediente,
                Disco = identity.Disco.ToString(),
                Carpeta = identity.Carpeta.ToString()
            };

            try
            {
                return await StorageStageTimer.MeasureAsync(
                    _logger,
                    "physical.total",
                    perfContext,
                    async () =>
                    {
                        _logger.LogInformation("inicio fase fisica requestId={RequestId}", context.RequestId);

                        var filePlan = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "physical.buildFilePlan",
                            perfContext,
                            () => _storagePlanBuilder.BuildFilePlanAsync(context, transactionResult));
                        var primaryFile = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "physical.copyFile",
                            perfContext,
                            () => _storageFileWriter.CopyAsync(filePlan, compensationPlan, context.RequestId));

                        var xmlModel = StorageStageTimer.Measure(
                            _logger,
                            "physical.buildXml",
                            perfContext,
                            () => _storageXmlBuilder.BuildXmlModel(context, transactionResult));
                        await StorageStageTimer.MeasureAsync(
                            _logger,
                            "physical.writeXml",
                            perfContext,
                            () => _storageXmlWriter.WriteAsync(filePlan, xmlModel, compensationPlan, context.RequestId));

                        var expedienteIndiceXmlResult = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "physical.updateExpedienteXml",
                            perfContext,
                            () => TryUpdateExpedienteIndiceXmlAsync(
                                context,
                                transactionResult,
                                filePlan,
                                compensationPlan));
                        await StorageStageTimer.MeasureAsync(
                            _logger,
                            "physical.cleanupTemporaryUpload",
                            perfContext,
                            () => CleanupConsumedTemporaryUploadsAsync(context));

                        _logger.LogInformation(
                            "fase fisica completada requestId={RequestId} idAlmacen={IdAlmacen}",
                            context.RequestId,
                            transactionResult.IdentityReservation.Identity.IdAlmacen);

                        return new StoragePhysicalStatusModel
                        {
                            RequestId = context.RequestId,
                            IdAlmacen = transactionResult.IdentityReservation.Identity.IdAlmacen,
                            NombreArchivoFinal = Path.GetFileName(primaryFile),
                            Estado = StorageDocumentState.Completed,
                            ErrorMessage = null,
                            FechaActualizacion = DateTime.UtcNow,
                            ExpedienteIndiceXmlResult = expedienteIndiceXmlResult,
                            InconsistenciaPostCommit = expedienteIndiceXmlResult?.Estado == "POST_COMMIT_INCONSISTENCY"
                                ? "Fallo actualización XML índice expediente. Requiere reconciliación."
                                : null
                        };
                    });
            }
            catch (Exception ex)
            {
                var cancellationConfirmed = true;
                if (_processingAdmission != null) {
                    try { await _processingAdmission.CancelAsync(context); }
                    catch { cancellationConfirmed = false; ex.Data["StorageProcessingCancellationBlocked"] = true; }
                }
                // If cancellation cannot be fenced durably, retain content for reconciliation instead of deleting dispatchable bytes.
                if (cancellationConfirmed) {
                try {
                await StorageStageTimer.MeasureAsync(
                    _logger,
                    "physical.compensation",
                    perfContext,
                    () => _compensationManager.ExecuteAsync(compensationPlan, context.RequestId));
                } catch (Exception secondary) {
                    ex.Data["StoragePhysicalCompensationSecondary"] = secondary;
                }
                }
                _logger.LogError("error fase fisica requestId={RequestId}", context.RequestId);

                throw ex as StoragePhysicalException
                      ?? new StoragePhysicalException("Error en fase física (FileSystem/XML)", ex);
            }
        }

        private async Task<ExpedienteIndiceXmlUpdateResult?> TryUpdateExpedienteIndiceXmlAsync(
            StorageContext context,
            StorageTransactionResult transactionResult,
            StorageFilePlanModel filePlan,
            StorageCompensationPlan compensationPlan)
        {
            if (_expedienteIndiceXmlService == null)
            {
                return null;
            }

            var naming = new StorageNamingResult
            {
                NombreArchivoPrincipal = filePlan.NombreArchivoPrincipal,
                NombreXml = filePlan.NombreXml,
                SegundoNombre = filePlan.SegundoNombreDocumental
            };

            var identity = transactionResult.IdentityReservation.Identity;
            var rutaGabineteDisco = Directory.GetParent(filePlan.RutaFinal)?.FullName ?? filePlan.RutaFinal;
            var folderName = new DirectoryInfo(filePlan.RutaFinal).Name;

            var physicalPath = new StoragePhysicalPathModel
            {
                StorageRoot = filePlan.StorageRoot,
                NombreGabinete = context.NombreGabinete,
                Disco = identity.Disco,
                Carpeta = identity.Carpeta,
                RutaGabineteDisco = rutaGabineteDisco,
                CarpetaLegacy = folderName,
                RutaFinal = filePlan.RutaFinal
            };

            try
            {
                var result = await _expedienteIndiceXmlService.ExecuteAsync(context, transactionResult, naming, physicalPath);
                _logger.LogInformation(
                    "resultado XML índice expediente requestId={RequestId} estado={Estado} updated={Updated} ruta={RutaArchivoXml}",
                    context.RequestId,
                    result.Estado,
                    result.Updated,
                    result.RutaArchivoXml);
                if (result.Updated && !string.IsNullOrWhiteSpace(result.RutaArchivoXml))
                {
                    compensationPlan.XmlIndiceExpedienteFinales.Add(result.RutaArchivoXml);
                }

                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    "error post-commit xml indice expediente requestId={RequestId} idAlmacen={IdAlmacen}",
                    context.RequestId,
                    identity.IdAlmacen);

                return new ExpedienteIndiceXmlUpdateResult
                {
                    Updated = false,
                    RutaArchivoXml = string.Empty,
                    Estado = "POST_COMMIT_INCONSISTENCY"
                };
            }
        }

        private async Task CleanupConsumedTemporaryUploadsAsync(StorageContext context)
        {
            if (_largeUploadService == null
                || context.Command?.StorageDocumentos == null
                || context.Command.StorageDocumentos.Count == 0)
            {
                return;
            }

            foreach (var documento in context.Command.StorageDocumentos)
            {
                if (string.IsNullOrWhiteSpace(documento.ArchivoTemporalId))
                {
                    continue;
                }

                try
                {
                    await _largeUploadService.DeleteCompletedAsync(
                        context.RutaTemporalId,
                        documento.ArchivoTemporalId,
                        context.UsuarioId);
                    _logger.LogInformation(
                        "upload temporal consumido limpiado requestId={RequestId} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId} usuarioId={UsuarioId}",
                        context.RequestId,
                        context.RutaTemporalId,
                        documento.ArchivoTemporalId,
                        context.UsuarioId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        "No fue posible limpiar upload temporal consumido requestId={RequestId} rutaTemporalId={RutaTemporalId} archivoTemporalId={ArchivoTemporalId} usuarioId={UsuarioId}",
                        context.RequestId,
                        context.RutaTemporalId,
                        documento.ArchivoTemporalId,
                        context.UsuarioId);
                }
            }
        }
    }
}
