using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Physical
{
    public interface IStorageDeletePhysicalExecutor
    {
        Task<StorageDeletePhysicalResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport mutationReport,
            CancellationToken cancellationToken = default);
    }

    public sealed class StorageDeletePhysicalExecutor : IStorageDeletePhysicalExecutor
    {
        private static readonly Regex NumberedSegmentRegex = new("^\\.\\d{4}$", RegexOptions.Compiled);
        private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".pdf", ".tif", ".tiff", ".jpg", ".jpeg", ".png", ".bmp", ".gif", ".txt", ".doc", ".docx", ".xls", ".xlsx"
        };

        private readonly IStorageRouteRepository _routeRepository;
        private readonly IStorageFolderLegacyPolicy _folderPolicy;
        private readonly IStoragePathResolver _pathResolver;
        private readonly IStorageDeleteCompensationService _compensationService;
        private readonly IStorageDeleteAuditService _auditService;
        private readonly ILogger<StorageDeletePhysicalExecutor> _logger;

        public StorageDeletePhysicalExecutor(
            IStorageRouteRepository routeRepository,
            IStorageFolderLegacyPolicy folderPolicy,
            IStoragePathResolver pathResolver,
            IStorageDeleteCompensationService compensationService,
            IStorageDeleteAuditService auditService,
            ILogger<StorageDeletePhysicalExecutor> logger)
        {
            _routeRepository = routeRepository;
            _folderPolicy = folderPolicy;
            _pathResolver = pathResolver;
            _compensationService = compensationService;
            _auditService = auditService;
            _logger = logger;
        }

        public async Task<StorageDeletePhysicalResult> ExecuteAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport mutationReport,
            CancellationToken cancellationToken = default)
        {
            if (context == null || mutationReport == null)
            {
                var invalidResult = StorageDeletePhysicalResult.Fail(
                    "DELETE_PHYSICAL_INVALID_REPORT",
                    "Mutation report requerido para fase física",
                    mutationReport?.IdAlmacen ?? 0,
                    context?.RequestId ?? string.Empty);
                await _auditService.WriteAsync(context, mutationReport, invalidResult, cancellationToken);
                return invalidResult;
            }

            if (!mutationReport.DbCommitSuccess || !mutationReport.ReadyForPhysicalPhase)
            {
                var skipped = StorageDeletePhysicalResult.Fail(
                    "DELETE_PHYSICAL_SKIPPED_DB_NOT_COMMITTED",
                    "Fase física omitida: handoff DB no confirmado",
                    mutationReport.IdAlmacen,
                    mutationReport.RequestId);
                await _auditService.WriteAsync(context, mutationReport, skipped, cancellationToken);
                return skipped;
            }

            try
            {
                var route = await _routeRepository.GetRouteAsync(mutationReport.NombreGabinete, context.DefaultDbAlias);
                if (route == null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
                {
                    var noRoute = StorageDeletePhysicalResult.Fail(
                        "DELETE_PHYSICAL_PATH_INVALID",
                        "No se encontró ruta de almacenamiento para gabinete",
                        mutationReport.IdAlmacen,
                        mutationReport.RequestId);
                    await _auditService.WriteAsync(context, mutationReport, noRoute, cancellationToken);
                    return noRoute;
                }

                var folder = _folderPolicy.ResolveFolder(
                    route.RutaAlmacenamiento,
                    mutationReport.NombreGabinete,
                    mutationReport.Disco,
                    mutationReport.Carpeta);

                var relativeFolder = Path.GetRelativePath(route.RutaAlmacenamiento, folder.RutaFinal);
                var safeFolder = _pathResolver.ResolveSafePath(route.RutaAlmacenamiento, relativeFolder);

                var deletedFiles = new List<string>();
                var missingFiles = new List<string>();
                var failedFiles = new List<string>();

                if (!Directory.Exists(safeFolder))
                {
                    missingFiles.Add("DIG");
                    missingFiles.Add("XML");
                    var missingResult = StorageDeletePhysicalResult.Ok(
                        mutationReport.IdAlmacen,
                        mutationReport.RequestId,
                        deletedFiles,
                        missingFiles);
                    await _auditService.WriteAsync(context, mutationReport, missingResult, cancellationToken);
                    return missingResult;
                }

                var prefix = $"DIG{mutationReport.IdAlmacen.ToString("D8", CultureInfo.InvariantCulture)}";
                var digCandidates = Directory.GetFiles(safeFolder, $"{prefix}*", SearchOption.TopDirectoryOnly)
                    .Where(IsAllowedDigCandidate)
                    .ToList();

                if (digCandidates.Count == 0)
                {
                    missingFiles.Add("DIG");
                }
                else
                {
                    foreach (var file in digCandidates)
                    {
                        DeletePhysicalFile(file, "DIG", deletedFiles, failedFiles);
                    }
                }

                var xmlPath = Path.Combine(safeFolder, $"FXL{mutationReport.IdAlmacen.ToString("D8", CultureInfo.InvariantCulture)}.xml");
                if (!File.Exists(xmlPath))
                {
                    missingFiles.Add("XML");
                }
                else
                {
                    DeletePhysicalFile(xmlPath, "XML", deletedFiles, failedFiles);
                }

                StorageDeletePhysicalResult result;
                if (failedFiles.Count == 0)
                {
                    result = StorageDeletePhysicalResult.Ok(
                        mutationReport.IdAlmacen,
                        mutationReport.RequestId,
                        deletedFiles,
                        missingFiles);
                }
                else
                {
                    var compensationExecuted = await _compensationService.ExecuteAsync(
                        context,
                        mutationReport,
                        "DEL-FS-PHYSICAL-PARTIAL",
                        failedFiles,
                        cancellationToken);

                    result = StorageDeletePhysicalResult.Fail(
                        compensationExecuted ? "DEL-FS-COMPENSATION-PERSISTED" : "DEL-FS-COMPENSATION-FAILED",
                        compensationExecuted
                            ? "Fase física con inconsistencias; compensación operativa ejecutada"
                            : "Fase física fallida y compensación no completada",
                        mutationReport.IdAlmacen,
                        mutationReport.RequestId,
                        deletedFiles,
                        missingFiles,
                        failedFiles,
                        compensationExecuted);
                }

                var xmlIndexMarked = await TryMarkXmlIndexReconciliationAsync(
                    context,
                    mutationReport,
                    cancellationToken);

                result = CloneWithXmlPolicy(result, xmlIndexMarked);
                await _auditService.WriteAsync(context, mutationReport, result, cancellationToken);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete physical phase failed requestId={RequestId} idAlmacen={IdAlmacen}",
                    mutationReport.RequestId,
                    mutationReport.IdAlmacen);

                var failed = StorageDeletePhysicalResult.Fail(
                    "DELETE_PHYSICAL_FAILED",
                    "Error inesperado en fase física",
                    mutationReport.IdAlmacen,
                    mutationReport.RequestId);
                await _auditService.WriteAsync(context, mutationReport, failed, cancellationToken);
                return failed;
            }
        }

        private static bool IsAllowedDigCandidate(string path)
        {
            var extension = Path.GetExtension(path);
            if (string.IsNullOrWhiteSpace(extension))
            {
                return false;
            }

            return AllowedExtensions.Contains(extension)
                || NumberedSegmentRegex.IsMatch(extension);
        }

        private static void DeletePhysicalFile(
            string absolutePath,
            string safeType,
            List<string> deletedFiles,
            List<string> failedFiles)
        {
            try
            {
                File.Delete(absolutePath);
                deletedFiles.Add($"{safeType}:{Path.GetFileName(absolutePath)}");
            }
            catch
            {
                failedFiles.Add($"{safeType}:{Path.GetFileName(absolutePath)}");
            }
        }

        private async Task<bool> TryMarkXmlIndexReconciliationAsync(
            StorageDeleteRestrictionContext context,
            StorageDeleteMutationReport mutationReport,
            CancellationToken cancellationToken)
        {
            if (!mutationReport.ExpedienteId.HasValue || mutationReport.ExpedienteId.Value <= 0)
            {
                return false;
            }

            try
            {
                var marked = await _compensationService.ExecuteAsync(
                    context,
                    mutationReport,
                    "DEL-FS-XML-INDEX-RECONCILE",
                    new[] { $"EXPEDIENTE:{mutationReport.ExpedienteId.Value}" },
                    cancellationToken);

                _logger.LogInformation(
                    "Delete XML index policy applied requestId={RequestId} idAlmacen={IdAlmacen} expedienteId={ExpedienteId} policy=mark_for_reconciliation persisted={Persisted}",
                    mutationReport.RequestId,
                    mutationReport.IdAlmacen,
                    mutationReport.ExpedienteId.Value,
                    marked);

                return marked;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Delete XML index policy persist failed requestId={RequestId} idAlmacen={IdAlmacen} expedienteId={ExpedienteId}",
                    mutationReport.RequestId,
                    mutationReport.IdAlmacen,
                    mutationReport.ExpedienteId.Value);
                return false;
            }
        }

        private static StorageDeletePhysicalResult CloneWithXmlPolicy(
            StorageDeletePhysicalResult source,
            bool xmlIndexMarked)
        {
            return new StorageDeletePhysicalResult
            {
                Success = source.Success,
                Code = source.Code,
                Message = source.Message,
                IdAlmacen = source.IdAlmacen,
                RequestId = source.RequestId,
                DeletedFiles = source.DeletedFiles,
                MissingFiles = source.MissingFiles,
                FailedFiles = source.FailedFiles,
                CompensationExecuted = source.CompensationExecuted,
                XmlIndexReconciliationMarked = xmlIndexMarked
            };
        }
    }
}
