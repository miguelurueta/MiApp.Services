using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Mappers;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Persistence
{
    public interface IRespuestaHistoricalDocumentProcessingPersistenceService
    {
        Task<RespuestaHistoricalDocumentProcessingPersistenceResult> PersistAsync(
            RespuestaHistoricalDocumentProcessingPersistenceRequest request,
            CancellationToken cancellationToken);
    }

    public sealed class RespuestaHistoricalDocumentProcessingPersistenceService : IRespuestaHistoricalDocumentProcessingPersistenceService
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
        private static readonly Regex WhitespaceRegex = new("\\s+", RegexOptions.Compiled);

        private readonly IRespuestaHistoricalDocumentIndexRepository _documentIndexRepository;
        private readonly IRespuestaHistoricalContextEventRepository _eventRepository;
        private readonly RespuestaHistoricalDocumentProcessingResultMapper _statusMapper;
        private readonly RespuestaHistoricalDocumentFragmentQualityGuard _qualityGuard;
        private readonly ILogger<RespuestaHistoricalDocumentProcessingPersistenceService> _logger;

        public RespuestaHistoricalDocumentProcessingPersistenceService(
            IRespuestaHistoricalDocumentIndexRepository documentIndexRepository,
            IRespuestaHistoricalContextEventRepository eventRepository,
            RespuestaHistoricalDocumentProcessingResultMapper statusMapper,
            RespuestaHistoricalDocumentFragmentQualityGuard qualityGuard,
            ILogger<RespuestaHistoricalDocumentProcessingPersistenceService> logger)
        {
            _documentIndexRepository = documentIndexRepository;
            _eventRepository = eventRepository;
            _statusMapper = statusMapper;
            _qualityGuard = qualityGuard;
            _logger = logger;
        }

        public async Task<RespuestaHistoricalDocumentProcessingPersistenceResult> PersistAsync(
            RespuestaHistoricalDocumentProcessingPersistenceRequest request,
            CancellationToken cancellationToken)
        {
            var sw = Stopwatch.StartNew();
            var validation = Validate(request);
            if (validation != null)
            {
                return validation;
            }

            var status = _statusMapper.MapStatus(request.DocumentProcessingStatus);
            var documentContextId = request.DocumentContextId;
            var fragmentCount = 0;
            var quality = _qualityGuard.Evaluate(request.ExtractedText);

            try
            {
                await InsertEventAsync(request, "ctx_hist_docproc_result_received", status, request.ErrorCode, request.UserMessage, null);

                var shouldPersistFragments = string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                    && quality.IsAccepted;

                if (string.Equals(status, RespuestaHistoricalDocumentExtractionStatuses.Ready, StringComparison.OrdinalIgnoreCase)
                    && !quality.IsAccepted)
                {
                    status = RespuestaHistoricalDocumentExtractionStatuses.LowQuality;
                    await InsertEventAsync(request, "ctx_hist_doc_quality_rejected", status, quality.RejectionCode, quality.RejectionReason, quality);
                }

                var fragments = shouldPersistFragments
                    ? BuildFragments(request.StableSourceId, request.ExtractedText!, request.FragmentMaxChars, request.MaxFragments)
                    : [];

                var updateResult = await _documentIndexRepository.UpdateExtractionAsync(new RespuestaHistoricalDocumentIndexRecord
                {
                    stable_source_id = request.StableSourceId,
                    content_hash = shouldPersistFragments ? ComputeSha256(NormalizeText(request.ExtractedText)) : null,
                    extraction_status = status,
                    extraction_error_code = request.ErrorCode ?? quality.RejectionCode,
                    extraction_error_message = Sanitize(request.UserMessage ?? quality.RejectionReason),
                    summary_text = shouldPersistFragments ? BuildSummary(fragments) : null,
                    fragments_json = shouldPersistFragments ? JsonSerializer.Serialize(fragments.Select(x => new { x.FragmentId, x.Sequence, x.Text }), JsonOptions) : null,
                    metadata_json = JsonSerializer.Serialize(BuildMetadata(request, quality), JsonOptions),
                    fragment_count = fragments.Count,
                    last_attempt_at = DateTime.UtcNow,
                    version = 1
                }, request.DefaultDbAlias, request.RequestId);

                if (!updateResult.success)
                {
                    await InsertEventAsync(request, "ctx_hist_status_updated", RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOC_INDEX_UPDATE_FAILED", updateResult.message, null);
                    return Fail(documentContextId, status, "CTX_HIST_DOC_INDEX_UPDATE_FAILED", updateResult.message);
                }

                await InsertEventAsync(request, "ctx_hist_status_updated", status, request.ErrorCode, request.UserMessage, null);

                if (shouldPersistFragments)
                {
                    foreach (var fragment in fragments)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        var exists = await _documentIndexRepository.ExistsFragmentHashAsync(fragment.FragmentHash, request.DefaultDbAlias, request.RequestId);
                        if (!exists.success)
                        {
                            return Fail(documentContextId, status, "CTX_HIST_DOC_FRAGMENT_DUPLICATE_CHECK_FAILED", exists.message);
                        }

                        if (exists.data)
                        {
                            await InsertEventAsync(request, "ctx_hist_fragment_skipped", status, "CTX_HIST_DOC_FRAGMENT_DUPLICATE", "Fragmento duplicado por hash", new { fragment.Sequence, fragment.FragmentHash });
                            continue;
                        }

                        var insert = await _documentIndexRepository.InsertFragmentAsync(new RespuestaHistoricalDocumentFragmentRecord
                        {
                            document_context_id = request.DocumentContextId.GetValueOrDefault(),
                            stable_source_id = request.StableSourceId,
                            stable_source_hash = ComputeSha256(request.StableSourceId),
                            fragment_id = fragment.FragmentId,
                            fragment_hash = fragment.FragmentHash,
                            sequence = fragment.Sequence,
                            fragment_text = fragment.Text,
                            token_estimate = Math.Max(1, fragment.Text.Length / 4),
                            metadata_json = JsonSerializer.Serialize(BuildFragmentMetadata(request), JsonOptions),
                            created_at = DateTime.UtcNow
                        }, request.DefaultDbAlias, request.RequestId);

                        if (!insert.success)
                        {
                            return Fail(documentContextId, status, "CTX_HIST_DOC_FRAGMENT_PERSIST_FAILED", insert.message);
                        }

                        fragmentCount++;
                        await InsertEventAsync(request, "ctx_hist_fragment_persisted", status, null, null, new { fragment.Sequence, fragment.FragmentHash });
                    }
                }
                else
                {
                    await InsertEventAsync(request, "ctx_hist_fragment_skipped", status, request.ErrorCode ?? quality.RejectionCode, request.UserMessage ?? quality.RejectionReason, null);
                }

                sw.Stop();
                _logger.LogInformation(
                    "ContextoHistorico DocumentProcessing persistence completed requestId={RequestId} usuarioId={UsuarioId} operationId={OperationId} stableSourceId={StableSourceId} docprocJobId={DocprocJobId} status={Status} fragmentCount={FragmentCount} durationMs={DurationMs}",
                    request.RequestId,
                    request.UsuarioId,
                    request.OperationId,
                    request.StableSourceId,
                    request.DocprocJobId,
                    status,
                    fragmentCount,
                    sw.ElapsedMilliseconds);

                return new RespuestaHistoricalDocumentProcessingPersistenceResult
                {
                    Success = true,
                    DocumentContextId = documentContextId,
                    ExtractionStatus = status,
                    FragmentCount = fragmentCount,
                    ContextSummaryUpdated = false
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                sw.Stop();
                var message = Sanitize(ex.Message);
                await InsertEventAsync(request, "ctx_hist_status_updated", RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOCPROC_PERSIST_UNEXPECTED", message, null);
                return Fail(documentContextId, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOCPROC_PERSIST_UNEXPECTED", message);
            }
        }

        private static RespuestaHistoricalDocumentProcessingPersistenceResult? Validate(RespuestaHistoricalDocumentProcessingPersistenceRequest request)
        {
            if (request == null)
            {
                return Fail(null, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_REQUEST_REQUIRED", "Request requerido");
            }

            if (request.IdRespuestaRadicado <= 0)
            {
                return Fail(request.DocumentContextId, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_ID_RESPUESTA_REQUIRED", "IdRespuestaRadicado requerido");
            }

            if (request.DocumentContextId.GetValueOrDefault() <= 0)
            {
                return Fail(request.DocumentContextId, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_DOCUMENT_CONTEXT_REQUIRED", "DocumentContextId requerido");
            }

            if (string.IsNullOrWhiteSpace(request.OperationId) || string.IsNullOrWhiteSpace(request.StableSourceId) || string.IsNullOrWhiteSpace(request.DefaultDbAlias))
            {
                return Fail(request.DocumentContextId, RespuestaHistoricalDocumentExtractionStatuses.Failed, "CTX_HIST_PERSISTENCE_REQUIRED_FIELDS", "OperationId, StableSourceId y DefaultDbAlias son requeridos");
            }

            return null;
        }

        private Task InsertEventAsync(
            RespuestaHistoricalDocumentProcessingPersistenceRequest request,
            string eventType,
            string status,
            string? errorCode,
            string? userMessage,
            object? payload)
        {
            return _eventRepository.InsertAsync(new RespuestaHistoricalContextEventRecord
            {
                operation_id = request.OperationId,
                event_type = eventType,
                event_status = status,
                id_respuesta_radicado = request.IdRespuestaRadicado,
                id_anexo_respuesta = request.IdAnexoRespuesta,
                payload_json = JsonSerializer.Serialize(new
                {
                    request.RequestId,
                    request.UsuarioId,
                    request.StableSourceId,
                    request.DocumentContextId,
                    request.DocprocJobId,
                    request.ProcessorType,
                    request.ProcessorJobId,
                    payload
                }, JsonOptions),
                error_code = errorCode,
                error_message = Sanitize(userMessage),
                created_at = DateTime.UtcNow,
                processed_at = DateTime.UtcNow
            }, request.DefaultDbAlias, request.RequestId);
        }

        private static List<RespuestaHistoricalDocumentProcessingFragment> BuildFragments(
            string stableSourceId,
            string text,
            int fragmentMaxChars,
            int maxFragments)
        {
            var normalized = NormalizeText(text);
            var maxChars = Math.Clamp(fragmentMaxChars, 250, 8_000);
            var maxCount = Math.Clamp(maxFragments, 1, 500);
            var fragments = new List<RespuestaHistoricalDocumentProcessingFragment>();

            for (var index = 0; index < normalized.Length && fragments.Count < maxCount; index += maxChars)
            {
                var sequence = fragments.Count + 1;
                var fragmentText = normalized.Substring(index, Math.Min(maxChars, normalized.Length - index)).Trim();
                if (fragmentText.Length == 0)
                {
                    continue;
                }

                fragments.Add(new RespuestaHistoricalDocumentProcessingFragment
                {
                    FragmentId = $"{stableSourceId}:fragment:{sequence}",
                    FragmentHash = ComputeSha256($"{stableSourceId}|{sequence}|{fragmentText}"),
                    Sequence = sequence,
                    Text = fragmentText
                });
            }

            return fragments;
        }

        private static object BuildMetadata(
            RespuestaHistoricalDocumentProcessingPersistenceRequest request,
            RespuestaHistoricalDocumentFragmentQualityResult quality)
        {
            return new
            {
                document_processing = new
                {
                    request.DocprocJobId,
                    request.ProcessorType,
                    request.ProcessorJobId,
                    request.OperationId,
                    request.StableSourceId,
                    status = request.DocumentProcessingStatus,
                    request.ErrorCode,
                    user_message = Sanitize(request.UserMessage)
                },
                quality = new
                {
                    quality.IsAccepted,
                    quality.RejectionCode,
                    quality.RejectionReason,
                    quality.TextLength,
                    quality.InvalidCharacterRatio,
                    quality.LooksBinary
                },
                artifacts = request.Artifacts.Select(x => new
                {
                    x.DocprocArtifactId,
                    x.ArtifactType,
                    x.LogicalRef,
                    x.ArtifactHash,
                    x.SizeBytes
                }).ToList(),
                custom = request.Metadata
            };
        }

        private static object BuildFragmentMetadata(RespuestaHistoricalDocumentProcessingPersistenceRequest request)
        {
            return new
            {
                request.OperationId,
                request.DocprocJobId,
                request.ProcessorType,
                request.ProcessorJobId,
                request.StableSourceId
            };
        }

        private static string BuildSummary(IReadOnlyCollection<RespuestaHistoricalDocumentProcessingFragment> fragments)
        {
            return string.Join(" ", fragments.OrderBy(x => x.Sequence).Select(x => x.Text)).Trim() switch
            {
                var text when text.Length > 1_000 => text[..1_000],
                var text => text
            };
        }

        private static string NormalizeText(string? text)
        {
            return WhitespaceRegex.Replace(text ?? string.Empty, " ").Trim();
        }

        private static string ComputeSha256(string? value)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(value ?? string.Empty));
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private static string? Sanitize(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            return value
                .Replace("\r", " ", StringComparison.Ordinal)
                .Replace("\n", " ", StringComparison.Ordinal)
                .Trim();
        }

        private static RespuestaHistoricalDocumentProcessingPersistenceResult Fail(
            long? documentContextId,
            string status,
            string errorCode,
            string? message)
        {
            return new RespuestaHistoricalDocumentProcessingPersistenceResult
            {
                Success = false,
                DocumentContextId = documentContextId,
                ExtractionStatus = status,
                FragmentCount = 0,
                ContextSummaryUpdated = false,
                ErrorCode = errorCode,
                UserMessage = Sanitize(message)
            };
        }
    }
}
