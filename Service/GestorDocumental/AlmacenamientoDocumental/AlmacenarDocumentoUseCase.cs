using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.DTOs.DTOs.Utilidades;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class AlmacenarDocumentoUseCase : IAlmacenarDocumentoUseCase
    {
        private readonly IDocumentStorageOrchestrator _orchestrator;
        private readonly IStorageLargeUploadService? _largeUploadService;
        private readonly ICabinetIndexResolutionPoint? _cabinetIndexResolutionPoint;
        private readonly IStorageAnexoRespuestaErrorFactory? _anexoRespuestaErrorFactory;
        private readonly ILogger<AlmacenarDocumentoUseCase> _logger;

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            IStorageLargeUploadService largeUploadService,
            ILogger<AlmacenarDocumentoUseCase> logger,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory = null)
            : this(orchestrator, logger, largeUploadService, null, anexoRespuestaErrorFactory)
        {
        }

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            IStorageLargeUploadService largeUploadService,
            ICabinetIndexResolutionPoint cabinetIndexResolutionPoint,
            ILogger<AlmacenarDocumentoUseCase> logger,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory = null)
            : this(orchestrator, logger, largeUploadService, cabinetIndexResolutionPoint, anexoRespuestaErrorFactory)
        {
        }

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            ILogger<AlmacenarDocumentoUseCase> logger,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory = null)
            : this(orchestrator, logger, null, null, anexoRespuestaErrorFactory)
        {
        }

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            ICabinetIndexResolutionPoint cabinetIndexResolutionPoint,
            ILogger<AlmacenarDocumentoUseCase> logger,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory = null)
            : this(orchestrator, logger, null, cabinetIndexResolutionPoint, anexoRespuestaErrorFactory)
        {
        }

        private AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            ILogger<AlmacenarDocumentoUseCase> logger,
            IStorageLargeUploadService? largeUploadService,
            ICabinetIndexResolutionPoint? cabinetIndexResolutionPoint,
            IStorageAnexoRespuestaErrorFactory? anexoRespuestaErrorFactory)
        {
            _orchestrator = orchestrator;
            _largeUploadService = largeUploadService;
            _cabinetIndexResolutionPoint = cabinetIndexResolutionPoint;
            _anexoRespuestaErrorFactory = anexoRespuestaErrorFactory;
            _logger = logger;
        }

        /// <summary>Ejecuta el almacenamiento documental y convierte los fallos al contrato público correlacionado.</summary>
        /// <param name="request">Solicitud y documentos que se almacenarán.</param>
        /// <param name="defaultDbAlias">Alias de base de datos de la operación.</param>
        /// <param name="usuario">Nombre del usuario de la operación.</param>
        /// <param name="usuarioId">Identificador del usuario autenticado.</param>
        /// <param name="ipTrans">Dirección de origen opcional de la transacción.</param>
        /// <returns>Envelope con el resultado de almacenamiento o los errores de la operación.</returns>
        public async Task<AppResponses<AlmacenarDocumentoResponse?>> ExecuteAsync(
            AlmacenarDocumentoRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null)
        {
            var requestId = StorageErrorResponseFactory.EnsureRequestId(request?.RequestId);
            var stopwatch = Stopwatch.StartNew();
            var perfContext = new StoragePerfContext
            {
                RequestId = requestId,
                NombreGabinete = request?.NombreGabinete,
                UsuarioId = usuarioId,
                IdExpediente = request?.Expediente?.IdExpediente
            };

            try
            {
                return await StorageStageTimer.MeasureAsync(
                    _logger,
                    "usecase.total",
                    perfContext,
                    async () =>
                    {
                        var validation = StorageStageTimer.Measure(
                            _logger,
                            "usecase.basicValidation",
                            perfContext,
                            () => ValidateRequest(request, defaultDbAlias, usuario, usuarioId, requestId));
                        if (validation != null)
                        {
                            return validation;
                        }

                        if (_largeUploadService != null)
                        {
                            await StorageStageTimer.MeasureAsync(
                                _logger,
                                "usecase.ensureUploadCompleted",
                                perfContext,
                                () => _largeUploadService.EnsureCompletedAsync(
                                    request.RutaTemporalId,
                                    request.Documentos.Select(d => d.ArchivoTemporalId).ToList(),
                                    usuarioId));
                        }

                        var context = StorageStageTimer.Measure(
                            _logger,
                            "usecase.contextBuild",
                            perfContext,
                            () => BuildStorageContext(request, defaultDbAlias, usuario, usuarioId, ipTrans, requestId));

                        if (_cabinetIndexResolutionPoint != null && ShouldResolveCabinetIndex(context))
                        {
                            await StorageStageTimer.MeasureAsync(
                                _logger,
                                "usecase.cabinetIndexResolution",
                                perfContext,
                                () => _cabinetIndexResolutionPoint.ResolveAsync(context));

                            ApplyResolvedExpedienteFromCabinetIndex(context, perfContext);
                        }

                        _logger.LogInformation(
                            "Inicio almacenamiento requestId={RequestId} usuarioId={UsuarioId} nombreGabinete={NombreGabinete}",
                            requestId,
                            usuarioId,
                            request.NombreGabinete);

                        var result = await StorageStageTimer.MeasureAsync(
                            _logger,
                            "usecase.orchestrator",
                            perfContext,
                            () => _orchestrator.ExecuteAsync(context));

                        var response = BuildResponse(result);

                        return new AppResponses<AlmacenarDocumentoResponse?>
                        {
                            success = true,
                            message = "OK",
                            data = response,
                            meta = new AppMeta { Status = "success", RequestId = requestId, ResponseVersion = "1.1" },
                            errors = Array.Empty<object>()
                        };
                    });
            }
            catch (StorageValidationException ex)
            {
                RegistrarErrorDeAlmacenamiento(
                    requestId,
                    usuarioId,
                    request?.NombreGabinete,
                    StorageErrorCatalog.StorageValidationFailed,
                    "validation",
                    stopwatch.ElapsedMilliseconds);
                return StorageErrorResponseFactory.BuildValidation<AlmacenarDocumentoResponse>(
                    ex.Errors,
                    requestId,
                    StorageErrorCatalog.StorageValidationFailed,
                    "storage");
            }
            catch (StorageTransactionException ex)
            {
                var anexoErrorCode = ResolveAnexoRespuestaErrorCode(ex);
                if (!string.IsNullOrWhiteSpace(anexoErrorCode) && _anexoRespuestaErrorFactory != null)
                {
                    var etapa = ex.Data["StorageAnexoRespuestaStage"] as string ?? "transaction";
                    var detalle = ex.Data["StorageAnexoRespuestaSafeDetail"] as string;
                    var causa = StorageErrorResponseFactory.KnownCause(ex);
                    var respuesta = _anexoRespuestaErrorFactory.Build<AlmacenarDocumentoResponse>(
                        anexoErrorCode, requestId, "anexoRespuesta", detalle);
                    respuesta.meta!.Metadata = new Dictionary<string, object?>
                    {
                        ["Stage"] = etapa,
                        ["Operation"] = "StoreDocument",
                        ["TechnicalCode"] = causa.Code,
                        ["TechnicalDetail"] = causa.Detail ?? (string.IsNullOrEmpty(detalle) ? null : detalle),
                        ["RollbackFailed"] = ex.Data.Contains("StorageRollbackSecondary"),
                        ["CompensationFailed"] = ex.Data.Contains("StorageCompensationSecondary")
                            || ex.Data["StorageCompensationStatus"] as string is "Failed" or "FAILED" or "Partial"
                    };
                    RegistrarErrorDeAlmacenamiento(
                        requestId, usuarioId, request?.NombreGabinete, anexoErrorCode,
                        StorageAnexoRespuestaErrorCatalog.Resolve(anexoErrorCode).MetaStatus,
                        stopwatch.ElapsedMilliseconds, etapa);
                    return respuesta;
                }

                RegistrarErrorDeAlmacenamiento(
                    requestId,
                    usuarioId,
                    request?.NombreGabinete,
                    StorageErrorCatalog.TransactionFailed,
                    "error",
                    stopwatch.ElapsedMilliseconds);
                return StorageErrorResponseFactory.BuildFromException<AlmacenarDocumentoResponse>(StorageErrorCatalog.TransactionFailed, requestId, "transaction", ex);
            }
            catch (StoragePhysicalException ex)
            {
                var code = ResolvePhysicalErrorCode(ex)
                    ?? (IsXmlError(ex.Message)
                    ? StorageErrorCatalog.XmlWriteFailed
                    : StorageErrorCatalog.FileSystemCopyFailed);
                RegistrarErrorDeAlmacenamiento(
                    requestId,
                    usuarioId,
                    request?.NombreGabinete,
                    code,
                    "error",
                    stopwatch.ElapsedMilliseconds);
                return StorageErrorResponseFactory.BuildFromException<AlmacenarDocumentoResponse>(code, requestId, "physical", ex);
            }
            catch (Exception ex)
            {
                RegistrarErrorDeAlmacenamiento(
                    requestId,
                    usuarioId,
                    request?.NombreGabinete,
                    StorageErrorCatalog.UnexpectedError,
                    "error",
                    stopwatch.ElapsedMilliseconds);
                return StorageErrorResponseFactory.BuildFromException<AlmacenarDocumentoResponse>(StorageErrorCatalog.UnexpectedError, requestId, "storage", ex);
            }
        }

        private static AppResponses<AlmacenarDocumentoResponse?> Validation(
            string code,
            string requestId,
            string field)
        {
            return StorageErrorResponseFactory.Build<AlmacenarDocumentoResponse>(code, requestId, field);
        }

        private static AppResponses<AlmacenarDocumentoResponse?>? ValidateRequest(
            AlmacenarDocumentoRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string requestId)
        {
            if (request == null)
            {
                return Validation(StorageErrorCatalog.RequestNull, requestId, "request");
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Validation(StorageErrorCatalog.AliasRequired, requestId, "defaultDbAlias");
            }

            if (string.IsNullOrWhiteSpace(usuario))
            {
                return Validation(StorageErrorCatalog.UserUnresolved, requestId, "usuario");
            }

            if (usuarioId <= 0)
            {
                return Validation(StorageErrorCatalog.UserUnresolved, requestId, "usuarioId");
            }

            if (request.Documentos == null || request.Documentos.Count == 0)
            {
                return Validation(StorageErrorCatalog.DocumentosRequired, requestId, "documentos");
            }

            if (string.IsNullOrWhiteSpace(request.NombreGabinete))
            {
                return Validation(StorageErrorCatalog.GabineteRequired, requestId, "nombreGabinete");
            }

            if (string.IsNullOrWhiteSpace(request.RutaTemporalId))
            {
                return Validation(StorageErrorCatalog.RutaTemporalRequired, requestId, "rutaTemporalId");
            }

            if (string.IsNullOrWhiteSpace(request.NombreDocumento))
            {
                return Validation(StorageErrorCatalog.StorageValidationFailed, requestId, "nombreDocumento");
            }

            return null;
        }

        private static AlmacenarDocumentoResponse BuildResponse(AlmacenarDocumentoResult result)
        {
            return new AlmacenarDocumentoResponse
            {
                Documento = new AlmacenarDocumentoInfo
                {
                    IdAlmacen = result.IdAlmacen,
                    IdRegistroProduccionDocumental = result.IdRegistroProduccionDocumental,
                    NombreArchivoFinal = result.NombreArchivoFinal
                },
                AnexoRespuesta = BuildAnexoRespuestaResponse(result),
                Indice = BuildIndiceResponse(result),
                Workflow = BuildWorkflowResponse(result)
            };
        }

        private static AlmacenarDocumentoAnexoRespuestaInfo? BuildAnexoRespuestaResponse(AlmacenarDocumentoResult result)
        {
            var report = result.AnexoRespuestaMutationReport;
            if (report == null)
            {
                return null;
            }

            return new AlmacenarDocumentoAnexoRespuestaInfo
            {
                IdAnexoRespuesta = report.IdAnexoRespuesta,
                IdRespuestaRadicado = report.IdRespuestaRadicado,
                IdAlmacen = report.IdAlmacen,
                NombreGabinete = report.NombreGabinete,
                NombreArchivo = report.NombreArchivo,
                Created = report.AnexoRespuestaCreated
            };
        }

        private static AlmacenarDocumentoIndiceInfo? BuildIndiceResponse(AlmacenarDocumentoResult result)
        {
            if (!result.IndexResolved && string.IsNullOrWhiteSpace(result.IndexProviderKey))
            {
                return null;
            }

            return new AlmacenarDocumentoIndiceInfo
            {
                ProviderKey = result.IndexProviderKey ?? string.Empty,
                Resolved = result.IndexResolved,
                SourceTrace = result.IndexSourceTrace
            };
        }

        private static AlmacenarDocumentoWorkflowInfo? BuildWorkflowResponse(AlmacenarDocumentoResult result)
        {
            if (!result.WorkflowLogInserted && result.IdTareaWorkflow == null && result.IdRutaWorkflow == null)
            {
                return null;
            }

            return new AlmacenarDocumentoWorkflowInfo
            {
                LogInserted = result.WorkflowLogInserted,
                IdTareaWorkflow = result.IdTareaWorkflow,
                IdRutaWorkflow = result.IdRutaWorkflow
            };
        }

        private static StorageContext BuildStorageContext(
            AlmacenarDocumentoRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans,
            string requestId)
        {
            var command = MiApp.Services.Service.Mapping.GestorDocumental.AlmacenamientoDocumental.StorageCommandManualMapper.MapToCommand(request, requestId);

            return new StorageContext
            {
                DefaultDbAlias = defaultDbAlias.Trim(),
                Usuario = usuario.Trim(),
                UsuarioId = usuarioId,
                RequestId = requestId,
                NombreGabinete = command.NombreGabinete,
                RutaTemporalId = command.RutaTemporalId,
                NombreDocumento = command.NombreDocumento,
                IpTrans = ipTrans,
                ArchivosTemporales = command.StorageDocumentos
                    .Select(d => d.ArchivoTemporalId)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .ToList(),
                Command = command,
                StorageCabinetIndexSeed = command.StorageCabinetIndexSeed
            };
        }

        private static bool ShouldResolveCabinetIndex(StorageContext context)
        {
            return context.StorageCabinetIndexSeed != null
                || (context.Command?.StorageCamposIndexacion?.Count ?? 0) > 0;
        }

        private void ApplyResolvedExpedienteFromCabinetIndex(StorageContext context, StoragePerfContext perfContext)
        {
            var resolved = context.CabinetIndexResolution?.ResolvedExpediente;
            if (resolved?.IdExpediente is not > 0 || context.Command == null)
            {
                return;
            }

            if (context.Command.StorageExpediente?.IdExpediente is > 0)
            {
                return;
            }

            var effectiveResolved = CompleteResolvedExpedienteClaseDocumentoFromTrd(context, resolved);

            context.Command = CloneWithExpediente(
                context.Command,
                MergeExpediente(context.Command.StorageExpediente, effectiveResolved));

            _logger.LogInformation(
                "CabinetIndex expediente aplicado requestId={RequestId} nombreGabinete={NombreGabinete} idExpediente={IdExpediente} sourceTrace={SourceTrace}",
                context.RequestId,
                context.NombreGabinete,
                resolved.IdExpediente,
                context.CabinetIndexResolution?.SourceTrace);
        }

        private StorageExpedienteInputModel CompleteResolvedExpedienteClaseDocumentoFromTrd(
            StorageContext context,
            StorageExpedienteInputModel resolved)
        {
            var trdIdTipoDocumento = context.Command?.StorageTrd?.IdTipoDocumento;
            if (resolved.IdClaseDocumento is > 0 || trdIdTipoDocumento is not > 0)
            {
                return resolved;
            }

            _logger.LogInformation(
                "CabinetIndex IdClaseDocumento fallback aplicado requestId={RequestId} usuarioId={UsuarioId} fase={Fase} stage={Stage} durationMs={DurationMs} provider={Provider} nombreGabinete={NombreGabinete} idExpediente={IdExpediente} idClaseDocumento={IdClaseDocumento} source={Source} metaStatus={MetaStatus} errorCode={ErrorCode}",
                context.RequestId,
                context.UsuarioId,
                "CabinetIndex",
                "usecase.cabinetIndexResolvedExpedienteFallback",
                0,
                context.CabinetIndexResolution?.ProviderName,
                context.NombreGabinete,
                resolved.IdExpediente,
                trdIdTipoDocumento.Value,
                "StorageTrd.IdTipoDocumento",
                "fallback",
                null);

            return new StorageExpedienteInputModel
            {
                IdExpediente = resolved.IdExpediente,
                IdTipoExpediente = resolved.IdTipoExpediente,
                IdTipoUnidadConservacion = resolved.IdTipoUnidadConservacion,
                IdUnidadConservacion = resolved.IdUnidadConservacion,
                IdTipoUnidadDocumental = resolved.IdTipoUnidadDocumental,
                IdClaseDocumento = trdIdTipoDocumento.Value,
                NombreExpediente = resolved.NombreExpediente,
                ClaseDocumento = resolved.ClaseDocumento,
                NombreUnidadConservacion = resolved.NombreUnidadConservacion
            };
        }

        private static StorageExpedienteInputModel MergeExpediente(
            StorageExpedienteInputModel? current,
            StorageExpedienteInputModel resolved)
        {
            return new StorageExpedienteInputModel
            {
                IdExpediente = current?.IdExpediente ?? resolved.IdExpediente,
                IdTipoExpediente = current?.IdTipoExpediente ?? resolved.IdTipoExpediente,
                IdTipoUnidadConservacion = current?.IdTipoUnidadConservacion ?? resolved.IdTipoUnidadConservacion,
                IdUnidadConservacion = current?.IdUnidadConservacion ?? resolved.IdUnidadConservacion,
                IdTipoUnidadDocumental = current?.IdTipoUnidadDocumental ?? resolved.IdTipoUnidadDocumental,
                IdClaseDocumento = current?.IdClaseDocumento ?? resolved.IdClaseDocumento,
                NombreExpediente = current?.NombreExpediente ?? resolved.NombreExpediente,
                ClaseDocumento = current?.ClaseDocumento ?? resolved.ClaseDocumento,
                NombreUnidadConservacion = current?.NombreUnidadConservacion ?? resolved.NombreUnidadConservacion
            };
        }

        private static AlmacenarDocumentoCommand CloneWithExpediente(
            AlmacenarDocumentoCommand command,
            StorageExpedienteInputModel expediente)
        {
            return new AlmacenarDocumentoCommand
            {
                NombreGabinete = command.NombreGabinete,
                RutaTemporalId = command.RutaTemporalId,
                NombreDocumento = command.NombreDocumento,
                RequestId = command.RequestId,
                StorageDocumentos = command.StorageDocumentos,
                StorageCamposIndexacion = command.StorageCamposIndexacion,
                StorageInventario = command.StorageInventario,
                StorageTrd = command.StorageTrd,
                StorageExpediente = expediente,
                StorageWorkflow = command.StorageWorkflow,
                StorageAnexoRespuesta = command.StorageAnexoRespuesta,
                StorageCabinetIndexSeed = command.StorageCabinetIndexSeed,
                FullText = command.FullText,
                NumeroPaginasDeclaradas = command.NumeroPaginasDeclaradas,
                TipoAlmacenamiento = command.TipoAlmacenamiento,
                EvaluarCamposObligatorios = command.EvaluarCamposObligatorios
            };
        }

        private static AppResponses<AlmacenarDocumentoResponse?> Error(
            string code,
            string requestId,
            string field,
            string details)
        {
            return StorageErrorResponseFactory.Build<AlmacenarDocumentoResponse>(code, requestId, field, details);
        }

        /// <summary>Registra el fallo público del almacenamiento con datos controlados para correlación.</summary>
        /// <param name="requestId">Identificador de la solicitud.</param>
        /// <param name="usuarioId">Identificador del usuario autenticado.</param>
        /// <param name="nombreGabinete">Gabinete de la operación.</param>
        /// <param name="errorCode">Código público que se devuelve al consumidor.</param>
        /// <param name="metaStatus">Estado funcional de la respuesta.</param>
        /// <param name="durationMs">Tiempo de ejecución en milisegundos.</param>
        /// <param name="etapa">Etapa específica cuando se conoce.</param>
        private void RegistrarErrorDeAlmacenamiento(
            string requestId,
            int usuarioId,
            string? nombreGabinete,
            string errorCode,
            string metaStatus,
            long durationMs,
            string? etapa = null)
        {
            _logger.LogError(
                "Storage error requestId={RequestId} usuarioId={UsuarioId} nombreGabinete={NombreGabinete} operation=StoreDocument stage={Stage} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs}",
                requestId,
                usuarioId,
                nombreGabinete,
                etapa ?? StorageErrorCatalog.Resolve(errorCode).Phase,
                errorCode,
                metaStatus,
                durationMs);
        }

        private static bool IsXmlError(string? message)
        {
            return !string.IsNullOrWhiteSpace(message)
                && message.IndexOf("XML", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static string? ResolvePhysicalErrorCode(StoragePhysicalException exception)
        {
            var status = exception.Data["StorageCompensationStatus"]?.ToString();
            if (string.IsNullOrWhiteSpace(status))
            {
                return null;
            }

            return status.Equals("Failed", StringComparison.OrdinalIgnoreCase)
                ? StorageErrorCatalog.CompensationFailed
                : StorageErrorCatalog.CompensationPersisted;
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
    }
}
