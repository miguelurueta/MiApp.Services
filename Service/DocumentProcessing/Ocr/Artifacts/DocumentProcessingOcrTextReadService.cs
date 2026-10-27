using System.Text;
using MiApp.Models.Models.DocumentProcessing.Core;
using MiApp.Models.Models.DocumentProcessing.Ocr;
using MiApp.Repository.Repositorio.DocumentProcessing.Core;
using MiApp.Repository.Repositorio.DocumentProcessing.Ocr.Configuration;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MiApp.Services.Service.DocumentProcessing.Ocr.Artifacts
{
    public interface IDocumentProcessingOcrTextReadService
    {
        Task<DocumentProcessingOcrTextResult> GetFullTextAsync(
            DocumentProcessingOcrTextRequest request,
            CancellationToken cancellationToken = default);

        Task<DocumentProcessingOcrChunkPageResult> GetChunksAsync(
            DocumentProcessingOcrChunkPageRequest request,
            CancellationToken cancellationToken = default);

        Task<DocumentProcessingOcrTextResult> ReconstructTextFromChunksAsync(
            DocumentProcessingOcrTextRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class DocumentProcessingOcrTextReadService : IDocumentProcessingOcrTextReadService
    {
        private const int DefaultChunkReadPageSize = 100;
        private const int MaxChunkReadPageSize = 200;

        private readonly MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? _storageProcessing;
        private readonly IDocumentProcessingRepository _documentProcessingRepository;
        private readonly IOcrArtifactRepository _artifactRepository;
        private readonly IOcrTextChunkRepository _chunkRepository;
        private readonly RespuestaHistoricalOcrOptions _options;
        private readonly ILogger<DocumentProcessingOcrTextReadService> _logger;

        public DocumentProcessingOcrTextReadService(
            IDocumentProcessingRepository documentProcessingRepository,
            IOcrArtifactRepository artifactRepository,
            IOcrTextChunkRepository chunkRepository,
            IOptions<RespuestaHistoricalOcrOptions> options,
            ILogger<DocumentProcessingOcrTextReadService> logger,
            MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.IStorageProcessingAdmissionService? storageProcessing = null)
        {
            _storageProcessing = storageProcessing;
            _documentProcessingRepository = documentProcessingRepository;
            _artifactRepository = artifactRepository;
            _chunkRepository = chunkRepository;
            _options = options?.Value ?? new RespuestaHistoricalOcrOptions();
            _logger = logger;
        }

        public async Task<DocumentProcessingOcrTextResult> GetFullTextAsync(
            DocumentProcessingOcrTextRequest request,
            CancellationToken cancellationToken = default)
        {
            var validation = ValidateTextRequest(request);
            if (validation != null)
            {
                return TextFail(validation.Value.Code, validation.Value.Message);
            }

            try
            {
                _logger.LogInformation(
                    "docproc_ocr_text_read_started docprocJobId={DocprocJobId} ocrJobId={OcrJobId}",
                    request.DocprocJobId,
                    request.OcrJobId);

                var resolved = await ResolveOcrJobAsync(request.DocprocJobId, request.OcrJobId, request.DefaultDbAlias);
                if (!resolved.Success)
                {
                    return TextFail(resolved.ErrorCode!, resolved.ErrorMessage!);
                }

                var artifacts = await _artifactRepository.ListByJobAsync(resolved.OcrJobId, request.DefaultDbAlias);
                var artifact = artifacts.FirstOrDefault(IsPlainTextArtifact);
                if (artifact == null)
                {
                    return TextFail("DOCPROC_OCR_PLAIN_TEXT_NOT_FOUND", "No existe artefacto plain_text para el job OCR.");
                }

                var resolvedPath = ResolveArtifactPath(artifact);
                if (!resolvedPath.Success)
                {
                    return TextFail(resolvedPath.ErrorCode!, resolvedPath.ErrorMessage!);
                }

                if (!File.Exists(resolvedPath.FullPath))
                {
                    return TextFail("DOCPROC_OCR_PLAIN_TEXT_FILE_NOT_FOUND", "El archivo plain_text.txt no existe en el almacenamiento configurado.");
                }

                var text = await File.ReadAllTextAsync(resolvedPath.FullPath, Encoding.UTF8, cancellationToken);
                _logger.LogInformation(
                    "docproc_ocr_text_read_completed docprocJobId={DocprocJobId} ocrJobId={OcrJobId} artifactId={ArtifactId} textLength={TextLength}",
                    resolved.DocprocJobId,
                    resolved.OcrJobId,
                    artifact.Id,
                    text.Length);

                return new DocumentProcessingOcrTextResult
                {
                    Success = true,
                    DocprocJobId = resolved.DocprocJobId,
                    OcrJobId = resolved.OcrJobId,
                    Text = text,
                    TextLength = text.Length,
                    Source = "plain_text",
                    Artifact = ToLocation(artifact)
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "docproc_ocr_text_read_failed docprocJobId={DocprocJobId} ocrJobId={OcrJobId}",
                    request.DocprocJobId,
                    request.OcrJobId);
                return TextFail("DOCPROC_OCR_TEXT_READ_FAILED", "No fue posible leer el texto OCR.");
            }
        }

        public async Task<DocumentProcessingOcrChunkPageResult> GetChunksAsync(
            DocumentProcessingOcrChunkPageRequest request,
            CancellationToken cancellationToken = default)
        {
            var validation = ValidateChunkRequest(request);
            if (validation != null)
            {
                return ChunkFail(validation.Value.Code, validation.Value.Message, request);
            }

            try
            {
                var resolved = await ResolveOcrJobAsync(request.DocprocJobId, request.OcrJobId, request.DefaultDbAlias);
                if (!resolved.Success)
                {
                    return ChunkFail(resolved.ErrorCode!, resolved.ErrorMessage!, request);
                }

                var total = await _chunkRepository.CountByOcrJobAsync(resolved.OcrJobId, request.DefaultDbAlias);
                var chunks = await _chunkRepository.ListPageByOcrJobAsync(
                    resolved.OcrJobId,
                    request.Page,
                    request.PageSize,
                    request.DefaultDbAlias);

                _logger.LogInformation(
                    "docproc_ocr_chunks_read_completed docprocJobId={DocprocJobId} ocrJobId={OcrJobId} page={Page} pageSize={PageSize} totalRecords={TotalRecords} returned={Returned}",
                    resolved.DocprocJobId,
                    resolved.OcrJobId,
                    request.Page,
                    request.PageSize,
                    total,
                    chunks.Count);

                return new DocumentProcessingOcrChunkPageResult
                {
                    Success = true,
                    DocprocJobId = resolved.DocprocJobId,
                    OcrJobId = resolved.OcrJobId,
                    Page = request.Page,
                    PageSize = request.PageSize,
                    TotalRecords = total,
                    TotalPages = total == 0 ? 0 : (int)Math.Ceiling(total / (double)request.PageSize),
                    Chunks = chunks.Select(ToView).ToList()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "docproc_ocr_chunks_read_failed docprocJobId={DocprocJobId} ocrJobId={OcrJobId} page={Page} pageSize={PageSize}",
                    request.DocprocJobId,
                    request.OcrJobId,
                    request.Page,
                    request.PageSize);
                return ChunkFail("DOCPROC_OCR_CHUNKS_READ_FAILED", "No fue posible leer los chunks OCR.", request);
            }
        }

        public async Task<DocumentProcessingOcrTextResult> ReconstructTextFromChunksAsync(
            DocumentProcessingOcrTextRequest request,
            CancellationToken cancellationToken = default)
        {
            var validation = ValidateTextRequest(request);
            if (validation != null)
            {
                return TextFail(validation.Value.Code, validation.Value.Message);
            }

            try
            {
                var resolved = await ResolveOcrJobAsync(request.DocprocJobId, request.OcrJobId, request.DefaultDbAlias);
                if (!resolved.Success)
                {
                    return TextFail(resolved.ErrorCode!, resolved.ErrorMessage!);
                }

                var total = await _chunkRepository.CountByOcrJobAsync(resolved.OcrJobId, request.DefaultDbAlias);
                var builder = new StringBuilder();
                var expectedIndex = 0;
                var cursor = 0;
                for (var page = 1; page <= Math.Max(1, (int)Math.Ceiling(total / (double)DefaultChunkReadPageSize)); page++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var chunks = await _chunkRepository.ListPageByOcrJobAsync(
                        resolved.OcrJobId,
                        page,
                        DefaultChunkReadPageSize,
                        request.DefaultDbAlias);

                    foreach (var chunk in chunks)
                    {
                        if (chunk.ChunkIndex != expectedIndex)
                        {
                            return TextFail("DOCPROC_OCR_CHUNK_INDEX_GAP", "La secuencia de chunks OCR no es consecutiva.");
                        }

                        var appendText = ResolveAppendText(chunk, cursor);
                        if (appendText == null)
                        {
                            return TextFail("DOCPROC_OCR_CHUNK_CHAR_GAP", "La cobertura de caracteres de chunks OCR tiene saltos.");
                        }

                        builder.Append(appendText.Value.Text);
                        cursor = appendText.Value.NextCursor;
                        expectedIndex++;
                    }
                }

                var text = builder.ToString();
                _logger.LogInformation(
                    "docproc_ocr_chunks_reconstruct_completed docprocJobId={DocprocJobId} ocrJobId={OcrJobId} chunkCount={ChunkCount} textLength={TextLength}",
                    resolved.DocprocJobId,
                    resolved.OcrJobId,
                    expectedIndex,
                    text.Length);

                return new DocumentProcessingOcrTextResult
                {
                    Success = true,
                    DocprocJobId = resolved.DocprocJobId,
                    OcrJobId = resolved.OcrJobId,
                    Text = text,
                    TextLength = text.Length,
                    Source = "chunks_fallback",
                    WarningCode = "DOCPROC_OCR_CANONICAL_SOURCE_PLAIN_TEXT",
                    WarningMessage = "plain_text.txt es la fuente canonica; la reconstruccion por chunks es fallback interno."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "docproc_ocr_chunks_reconstruct_failed docprocJobId={DocprocJobId} ocrJobId={OcrJobId}",
                    request.DocprocJobId,
                    request.OcrJobId);
                return TextFail("DOCPROC_OCR_CHUNKS_RECONSTRUCT_FAILED", "No fue posible reconstruir el texto OCR desde chunks.");
            }
        }

        private async Task<ResolvedOcrJob> ResolveOcrJobAsync(long docprocJobId, long ocrJobId, string defaultDbAlias)
        {
            DocumentProcessingJob? job = null;
            if (docprocJobId > 0)
            {
                job = await _documentProcessingRepository.GetJobAsync(docprocJobId, defaultDbAlias);
            }
            else if (ocrJobId > 0)
            {
                job = await _documentProcessingRepository.GetJobByProcessorAsync(
                    DocumentProcessingProcessors.Ocr,
                    ocrJobId,
                    defaultDbAlias);
            }

            if (job == null)
            {
                return ResolvedOcrJob.Fail("DOCPROC_OCR_JOB_NOT_FOUND", "No existe job Document Processing OCR para la solicitud.");
            }

            if (!string.Equals(job.ProcessorType, DocumentProcessingProcessors.Ocr, StringComparison.OrdinalIgnoreCase))
            {
                return ResolvedOcrJob.Fail("DOCPROC_OCR_PROCESSOR_INVALID", "El job Document Processing no corresponde al procesador OCR.");
            }

            if (!job.ProcessorJobId.HasValue || job.ProcessorJobId.Value <= 0)
            {
                return ResolvedOcrJob.Fail("DOCPROC_OCR_PROCESSOR_JOB_REQUIRED", "El job Document Processing no tiene ocrJobId asociado.");
            }

            if (_storageProcessing != null && !string.IsNullOrWhiteSpace(job.StoredGabinete) && job.StoredIdDocumento is > 0) {
                try {
                    if (!await _storageProcessing.IsCurrentAsync(defaultDbAlias, job.StoredGabinete, job.StoredIdDocumento.Value, job.Id))
                        return ResolvedOcrJob.Fail("DOCPROC_OCR_CONTENT_NOT_CURRENT", "No se puede verificar la vigencia del contenido documental.");
                }
                catch { return ResolvedOcrJob.Fail("DOCPROC_OCR_CONTENT_NOT_CURRENT", "No se puede verificar la vigencia del contenido documental."); }
            }
            return new ResolvedOcrJob
            {
                Success = true,
                DocprocJobId = job.Id,
                OcrJobId = job.ProcessorJobId.Value
            };
        }

        private ArtifactPathResolution ResolveArtifactPath(OcrArtifact artifact)
        {
            var root = ResolveRootPath();
            var relativePath = artifact.RelativePath;
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                relativePath = Path.GetFileName(artifact.ArtifactPath);
            }

            if (string.IsNullOrWhiteSpace(relativePath))
            {
                return ArtifactPathResolution.Fail("DOCPROC_OCR_ARTIFACT_PATH_REQUIRED", "El artefacto OCR no tiene relative_path.");
            }

            var fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            var rootWithSeparator = root.EndsWith(Path.DirectorySeparatorChar)
                ? root
                : root + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                return ArtifactPathResolution.Fail("DOCPROC_OCR_ARTIFACT_PATH_INVALID", "La ruta portable del artefacto OCR no pertenece al root configurado.");
            }

            return new ArtifactPathResolution { Success = true, FullPath = fullPath };
        }

        private string ResolveRootPath()
        {
            var configured = !string.IsNullOrWhiteSpace(_options.ArtifactStorage.RootPath)
                ? _options.ArtifactStorage.RootPath
                : _options.ArtifactsRootPath;
            var root = string.IsNullOrWhiteSpace(configured)
                ? Path.Combine(Path.GetTempPath(), "DocuArchiCore", "DocumentProcessing", "OcrArtifacts")
                : configured.Trim();
            return Path.GetFullPath(root);
        }

        private static (string Text, int NextCursor)? ResolveAppendText(OcrTextChunk chunk, int cursor)
        {
            var value = chunk.ChunkText ?? string.Empty;
            if (!chunk.CharStart.HasValue || !chunk.CharEnd.HasValue)
            {
                return (value, cursor + value.Length);
            }

            if (chunk.CharStart.Value > cursor)
            {
                return null;
            }

            var skip = Math.Max(0, cursor - chunk.CharStart.Value);
            if (skip >= value.Length)
            {
                return (string.Empty, Math.Max(cursor, chunk.CharEnd.Value));
            }

            return (value[skip..], chunk.CharEnd.Value);
        }

        private static bool IsPlainTextArtifact(OcrArtifact artifact)
        {
            return string.Equals(artifact.ArtifactType, OcrArtifactTypes.PlainText, StringComparison.OrdinalIgnoreCase);
        }

        private static DocumentProcessingOcrArtifactLocation ToLocation(OcrArtifact artifact)
        {
            return new DocumentProcessingOcrArtifactLocation
            {
                ArtifactId = artifact.Id,
                ArtifactType = artifact.ArtifactType,
                StorageProvider = string.IsNullOrWhiteSpace(artifact.StorageProvider) ? "FileSystem" : artifact.StorageProvider,
                StorageRootKey = string.IsNullOrWhiteSpace(artifact.StorageRootKey) ? "OCR_ARTIFACTS" : artifact.StorageRootKey,
                RelativePath = artifact.RelativePath ?? string.Empty,
                ArtifactHash = artifact.ArtifactHash,
                SizeBytes = artifact.SizeBytes,
                MimeType = artifact.MimeType,
                CreatedAt = artifact.CreatedAt
            };
        }

        private static DocumentProcessingOcrChunkView ToView(OcrTextChunk chunk)
        {
            return new DocumentProcessingOcrChunkView
            {
                Id = chunk.Id,
                ChunkIndex = chunk.ChunkIndex,
                ChunkText = chunk.ChunkText,
                ChunkHash = chunk.ChunkHash,
                CharStart = chunk.CharStart,
                CharEnd = chunk.CharEnd,
                TokenCount = chunk.TokenCount,
                PageNumber = chunk.PageNumber
            };
        }

        private static (string Code, string Message)? ValidateTextRequest(DocumentProcessingOcrTextRequest request)
        {
            if (request == null)
            {
                return ("DOCPROC_OCR_TEXT_REQUEST_REQUIRED", "La solicitud de lectura OCR es obligatoria.");
            }

            if (request.DocprocJobId <= 0 && request.OcrJobId <= 0)
            {
                return ("DOCPROC_OCR_JOB_ID_REQUIRED", "docprocJobId u ocrJobId es obligatorio.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("DOCPROC_OCR_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static (string Code, string Message)? ValidateChunkRequest(DocumentProcessingOcrChunkPageRequest request)
        {
            if (request == null)
            {
                return ("DOCPROC_OCR_CHUNK_REQUEST_REQUIRED", "La solicitud de chunks OCR es obligatoria.");
            }

            if (request.DocprocJobId <= 0 && request.OcrJobId <= 0)
            {
                return ("DOCPROC_OCR_JOB_ID_REQUIRED", "docprocJobId u ocrJobId es obligatorio.");
            }

            if (request.Page < 1)
            {
                return ("DOCPROC_OCR_CHUNK_PAGE_INVALID", "page debe ser mayor o igual a 1.");
            }

            if (request.PageSize < 1 || request.PageSize > MaxChunkReadPageSize)
            {
                return ("DOCPROC_OCR_CHUNK_PAGE_SIZE_INVALID", $"pageSize debe estar entre 1 y {MaxChunkReadPageSize}.");
            }

            if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return ("DOCPROC_OCR_ALIAS_REQUIRED", "defaultDbAlias es obligatorio.");
            }

            return null;
        }

        private static DocumentProcessingOcrTextResult TextFail(string code, string message)
        {
            return new DocumentProcessingOcrTextResult
            {
                Success = false,
                ErrorCode = code,
                ErrorMessage = message
            };
        }

        private static DocumentProcessingOcrChunkPageResult ChunkFail(
            string code,
            string message,
            DocumentProcessingOcrChunkPageRequest? request)
        {
            return new DocumentProcessingOcrChunkPageResult
            {
                Success = false,
                Page = request?.Page ?? 0,
                PageSize = request?.PageSize ?? 0,
                ErrorCode = code,
                ErrorMessage = message
            };
        }

        private sealed class ResolvedOcrJob
        {
            public bool Success { get; set; }
            public long DocprocJobId { get; set; }
            public long OcrJobId { get; set; }
            public string? ErrorCode { get; set; }
            public string? ErrorMessage { get; set; }

            public static ResolvedOcrJob Fail(string code, string message)
            {
                return new ResolvedOcrJob
                {
                    Success = false,
                    ErrorCode = code,
                    ErrorMessage = message
                };
            }
        }

        private sealed class ArtifactPathResolution
        {
            public bool Success { get; set; }
            public string FullPath { get; set; } = string.Empty;
            public string? ErrorCode { get; set; }
            public string? ErrorMessage { get; set; }

            public static ArtifactPathResolution Fail(string code, string message)
            {
                return new ArtifactPathResolution
                {
                    Success = false,
                    ErrorCode = code,
                    ErrorMessage = message
                };
            }
        }
    }
}
