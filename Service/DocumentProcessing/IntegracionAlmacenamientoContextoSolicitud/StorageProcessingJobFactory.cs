using System.Text.Json;
using MiApp.DTOs.DTOs.DocumentProcessing.Ocr;
using MiApp.DTOs.DTOs.DocumentProcessing.Office;
using MiApp.Models.Models.DocumentProcessing.Core;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Models.Models.DocumentProcessing.Office;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.DocumentProcessing.Ocr.Configuration;
using MiApp.Services.Service.DocumentProcessing.Office.Configuration;
using Microsoft.Extensions.Options;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingJobFactory
{
    Task<DocumentProcessingJobAccepted> CreateAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file, CancellationToken token = default);
}

// This prepares existing processor jobs, never invokes an extractor. The
// repository commits the parent, processor child and reservation together.
public sealed class StorageProcessingJobFactory(IStorageProcessingDispatchRepository dispatches,
    IStorageProcessingFileSourceResolver sources, IDocumentProcessingRepository jobs,
    IOcrConfigurationResolver ocrConfigurations, IOfficeConfigurationResolver officeConfigurations,
    IOptions<RespuestaHistoricalOcrOptions>? ocrRuntime = null) : IStorageProcessingJobFactory
{
    /// <summary>Prepara el hijo nativo con el perfil de la intención y delega su confirmación atómica sin extraer texto.</summary>
    /// <param name="claim">Reserva acreditada con familia y versión de perfil.</param>
    /// <param name="file">Archivo concreto del manifest confirmado.</param>
    /// <param name="token">Cancelación de resolución y escritura.</param>
    /// <returns>Aceptación o replay del trabajo existente; rechaza fallback o una configuración incompatible.</returns>
    /// <remarks>CreateAsync implementa IStorageProcessingJobFactory y conserva ese contrato público; excepción LEG-07.</remarks>
    public async Task<DocumentProcessingJobAccepted> CreateAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file, CancellationToken token = default)
    {
        var existing = await dispatches.GetAsync(claim.Identity, claim.Intent.Id, file.Id, token);
        if (existing is not null) {
            var expected = StorageProcessingDispatchIdentity.ForFile(claim.Intent, file);
            StorageProcessingCanonicalIdentity.RequireEquivalent(expected, new(existing.DispatchKey, existing.CanonicalIdentity));
            return await Accepted(existing, claim.Identity.Scope.Alias, token);
        }
        if (!claim.CanCreateJobs) throw new StorageProcessingException("STORAGE_PROCESSING_POLICY_CHANGED");
        var source = await sources.ResolveAsync(claim, file, token);
        var processor = DocumentProcessingService.SelectProcessor(source.FileExtension);
        var key = StorageProcessingDispatchIdentity.ForFile(claim.Intent, file);
        var operation = "storage-dispatch:" + key.Digest;
        var parent = new DocumentProcessingJob {
            OperationId = operation, SourceType = DocumentProcessingSources.StoredDocument,
            StoredAlias = claim.Identity.Scope.Alias, StoredGabinete = claim.Identity.Cabinet, StoredIdDocumento = claim.Identity.DocumentId,
            StableSourceId = source.StableSourceId, InputFilePath = source.InputFilePath, InputFileHash = source.InputFileHash,
            InputFileSizeBytes = source.FileSizeBytes, FileExtension = source.FileExtension, DetectedMimeType = source.DetectedMimeType,
            ProcessorType = processor, Status = processor == DocumentProcessingProcessors.Unsupported ? "unsupported" : "queued",
            RequestedOutputJson = "[\"text\"]", MetadataJson = JsonSerializer.Serialize(new { requestId = claim.Intent.RequestId, executionMode = "async", intentId = claim.Intent.Id }),
            CreatedAt = DateTime.UtcNow
        };
        OcrJob? ocr = null; OfficeJob? office = null;
        if (processor == DocumentProcessingProcessors.Ocr) {
            if (ocrRuntime is not null && !ocrRuntime.Value.Enabled)
                throw new StorageProcessingException("STORAGE_PROCESSING_PROVIDER_BUSY");
            var configuration = await ocrConfigurations.ResolveAsync(new ResolveOcrConfigurationRequestDto {
                OperationId = operation, StableSourceId = source.StableSourceId, FileExtension = source.FileExtension,
                SourceKind = OcrDocumentProcessorAdapter.ResolveOcrSourceKind(source.FileExtension), RequestedProfileKey = claim.Intent.ProfileKey,
                FileSizeBytes = source.FileSizeBytes, DefaultDbAlias = claim.Identity.Scope.Alias
            }, token);
            if (!configuration.Success || configuration.UsedFallback || configuration.ProfileConfigId is null)
                throw new StorageProcessingException("STORAGE_PROCESSING_OCR_CONFIGURATION_INVALID");
            // The public snapshot DTO intentionally omits persistence IDs.
            // Persist an internal worker snapshot without changing that DTO.
            var selected = JsonSerializer.Deserialize<OcrConfigurationSnapshot>(JsonSerializer.Serialize(configuration.Snapshot), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
            selected.ProfileConfigId = configuration.ProfileConfigId;
            selected.EngineConfigId = configuration.EngineConfigId;
            selected.MaxParallelJobs = 1;
            ocr = new() {
                OperationId = operation, StableSourceId = source.StableSourceId, InputFilePath = source.InputFilePath,
                InputFileHash = source.InputFileHash, InputFileSizeBytes = source.FileSizeBytes, ProfileConfigId = configuration.ProfileConfigId,
                Provider = configuration.Provider, Status = "queued", SelectedConfigJson = JsonSerializer.Serialize(selected, new JsonSerializerOptions(JsonSerializerDefaults.Web)), CreatedAt = DateTime.UtcNow
            };
        }
        else if (processor == DocumentProcessingProcessors.Office) {
            var configuration = await officeConfigurations.ResolveAsync(new ResolveOfficeConfigurationRequestDto {
                OperationId = operation, StableSourceId = source.StableSourceId, FileExtension = source.FileExtension,
                FileSizeBytes = source.FileSizeBytes, DefaultDbAlias = claim.Identity.Scope.Alias,
                RequestedProfileKey = claim.Policy.ProcessorType == "OFFICE" ? claim.Intent.ProfileKey : null
            }, token);
            if (!configuration.Success || configuration.UsedFallback || configuration.ProfileConfigId is null || !configuration.Snapshot.EnableTextExtraction)
                throw new StorageProcessingException("STORAGE_PROCESSING_OFFICE_CONFIGURATION_INVALID");
            office = new() {
                OperationId = operation, StableSourceId = source.StableSourceId, InputFilePath = source.InputFilePath,
                InputFileHash = source.InputFileHash, InputFileSizeBytes = source.FileSizeBytes, ProfileConfigId = configuration.ProfileConfigId,
                Provider = configuration.Provider, Status = "queued", SelectedConfigJson = JsonSerializer.Serialize(configuration.Snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web)), CreatedAt = DateTime.UtcNow
            };
        }
        else parent.ErrorCode = "DOCPROC_PROCESSOR_UNSUPPORTED";
        var dispatch = await dispatches.CreateAsync(claim, file, parent, ocr, office, token);
        return await Accepted(dispatch, claim.Identity.Scope.Alias, token);
    }

    private async Task<DocumentProcessingJobAccepted> Accepted(StorageProcessingDispatch dispatch, string alias, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var job = dispatch.DocprocJobId.HasValue ? await jobs.GetJobAsync(dispatch.DocprocJobId.Value, alias) : null;
        if (job is null) throw new StorageProcessingException("STORAGE_PROCESSING_DISPATCH_JOB_MISSING");
        return new() { JobId = job.Id, Status = job.Status, ProcessorType = job.ProcessorType,
            Accepted = job.Status is "queued" or "processing", StatusUrl = "/api/document-processing/jobs/" + job.Id };
    }
}
