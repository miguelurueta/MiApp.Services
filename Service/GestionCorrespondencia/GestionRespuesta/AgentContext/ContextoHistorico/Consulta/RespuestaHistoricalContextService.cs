using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;
using System.Text.Json;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Consulta
{
    public sealed class RespuestaHistoricalContextService : IRespuestaHistoricalContextService
    {
        private const int DefaultMaxRespuestas = 10;
        private const int DefaultMaxDocumentos = 20;
        private const int MaxRespuestas = 25;
        private const int MaxDocumentos = 50;
        private const int TramiteOnlyMaxRespuestas = 5;
        private const int TramiteOnlyMaxDocumentos = 10;

        private readonly IRespuestaHistoricalContextReadRepository _repository;
        private readonly IAgentContextHistoricalAdapter? _adapter;
        private readonly ILogger<RespuestaHistoricalContextService> _logger;

        public RespuestaHistoricalContextService(
            IRespuestaHistoricalContextReadRepository repository,
            ILogger<RespuestaHistoricalContextService> logger, IAgentContextHistoricalAdapter? adapter = null)
        {
            _adapter = adapter;
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalContextResponseDto>> GetContextAsync(
            RespuestaHistoricalContextRequestDto? request, string defaultDbAlias, int usuarioId, string requestId)
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            var docs = new List<RespuestaHistoricalDocumentReadModel>();
            AppResponses<RespuestaHistoricalContextResponseDto> result;
            try
            {
                if (_adapter?.Enabled == true) await _adapter.AuthorizeAsync([], defaultDbAlias);
                result = await GetLegacyContextAsync(request, defaultDbAlias, usuarioId, requestId, rows => docs = rows);
                if (_adapter?.Enabled == true && result.success)
                    result.data.AgentContext = await _adapter.AdaptAsync(result.data, docs, defaultDbAlias, usuarioId);
            }
            catch (Exception cause)
            {
                result = Failure(RespuestaHistoricalContextErrorCatalog.Unexpected, requestId, string.Empty,
                    [new AgentContextReadDiagnostic { Cause = cause, Operation = "adapt-context" }]);
            }
            if (_adapter?.Enabled == true && !result.success)
                result.data.AgentContext = new() { RequestId = requestId, ContextRequestId = Guid.NewGuid().ToString("D"),
                    ContextStatus = "failed", MissingData = ["No fue posible entregar contexto verificable."] };
            if (!result.success)
                _logger.LogWarning("Context failure requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
                    requestId, "context-read", result.meta?.Metadata?.GetValueOrDefault("Operation"),
                    result.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code, result.meta?.Status, elapsed.ElapsedMilliseconds, usuarioId);
            return result;
        }

        private async Task<AppResponses<RespuestaHistoricalContextResponseDto>> GetLegacyContextAsync(
            RespuestaHistoricalContextRequestDto? request, string defaultDbAlias, int usuarioId, string requestId,
            Action<List<RespuestaHistoricalDocumentReadModel>> capture)
        {
            var startedAt = DateTime.UtcNow;
            try
            {
                var validation = ValidateRequest(request, defaultDbAlias, usuarioId, requestId);
                if (!validation.success)
                {
                    return validation;
                }

                var normalized = NormalizeQuery(request!);
                var contextResult = await _repository.SearchContextAsync(normalized, defaultDbAlias, requestId);
                if (!contextResult.success)
                {
                    return Failure(
                        RespuestaHistoricalContextErrorCatalog.RepositoryFailed,
                        requestId,
                        contextResult.message,
                        contextResult.errors);
                }

                var contextRows = contextResult.data ?? [];
                var response = BuildBaseResponse(request!, normalized, requestId, contextRows);
                if (contextRows.Count == 0)
                {
                    response.ContextStatus = "empty";
                    response.DatosFaltantes.Add("No hay contexto historico preparado para los filtros enviados.");
                    return Success(response, "Sin resultados", requestId);
                }

                var ids = contextRows.Select(x => x.IdRespuestaRadicado).Where(x => x > 0).Distinct().ToArray();
                var documentResult = await _repository.SearchDocumentsAsync(ids, normalized, defaultDbAlias, requestId);
                if (!documentResult.success)
                {
                    return Failure(
                        RespuestaHistoricalContextErrorCatalog.RepositoryFailed,
                        requestId,
                        documentResult.message,
                        documentResult.errors);
                }

                var documents = documentResult.data ?? [];
                if (_adapter?.Enabled == true)
                {
                    var selected = await _adapter.AuthorizeAsync(documents, defaultDbAlias);
                    if (selected.Count != documents.Count || contextRows.Any(c => !selected.Any(d => d.IdRespuestaRadicado == c.IdRespuestaRadicado))) throw new UnauthorizedAccessException();
                    documents = selected;
                }
                capture(documents);
                response.Respuestas = contextRows.Select(x => MapContextItem(x, request!.IncluirResumen)).ToList();
                response.Documentos = documents.Select(x => MapDocument(x, request!.IncluirResumen, request!.IncluirFragmentos, _adapter?.Enabled == true)).ToList();
                response.Fuentes = BuildSources(response.Respuestas, response.Documentos, response.Limits.Truncated);
                response.SourceCoverage.RespuestasEncontradas = response.Respuestas.Count;
                response.SourceCoverage.DocumentosEncontrados = response.Documentos.Count;
                response.SourceCoverage.DocumentosPendientes = documents.Count(x =>
                    string.Equals(x.ExtractionStatus, "pending", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(x.ExtractionStatus, "pending_ocr", StringComparison.OrdinalIgnoreCase));
                response.SourceCoverage.DocumentosFallidos = documents.Count(x =>
                    string.Equals(x.ExtractionStatus, "failed", StringComparison.OrdinalIgnoreCase));
                response.SourceCoverage.UsaSoloReadModel = true;
                response.SourceCoverage.Truncated = response.Limits.Truncated || documents.Count >= normalized.MaxDocumentos;
                response.SourceCoverage.FragmentosOmitidos = !request.IncluirFragmentos;
                response.SourceCoverage.ResumenOmitido = !request.IncluirResumen;
                response.ContextStatus = ResolveContextStatus(contextRows, documents);
                response.SourceCoverage.AfirmacionesSinSoporte = response.ContextStatus is "partial" or "empty";

                if (!request.IncluirUrlsTemporales)
                {
                    response.Warnings.Add("No se devuelven URLs temporales, bytes ni paths fisicos como evidencia para IA.");
                }

                response.Warnings.Add("El historico es referencia institucional y no prueba los hechos del caso actual.");
                response.Warnings.Add("El contexto historico es referencia institucional/precedente operativo; no debe usarse como unica fuente para afirmaciones facticas del borrador.");

                _logger.LogInformation(
                    "RespuestaHistoricalContextService requestId={RequestId} usuarioId={UsuarioId} alias={Alias} status={Status} metaStatus={MetaStatus} errorCode={ErrorCode} filtros={Filtros} respuestas={Respuestas} documentos={Documentos} fuentes={Fuentes} fragmentos={Fragmentos} truncado={Truncado} fragmentosOmitidos={FragmentosOmitidos} resumenOmitido={ResumenOmitido} durationMs={DurationMs}",
                    requestId,
                    usuarioId,
                    defaultDbAlias,
                    response.ContextStatus,
                    response.ContextStatus,
                    "none",
                    BuildSafeFilterSummary(normalized),
                    response.Respuestas.Count,
                    response.Documentos.Count,
                    response.Fuentes.Count,
                    response.Documentos.Sum(x => x.Fragmentos.Count),
                    response.SourceCoverage.Truncated,
                    response.SourceCoverage.FragmentosOmitidos,
                    response.SourceCoverage.ResumenOmitido,
                    (DateTime.UtcNow - startedAt).TotalMilliseconds);

                return Success(response, "OK", requestId);
            }
            catch (Exception ex)
            {
                return Failure(
                    RespuestaHistoricalContextErrorCatalog.Unexpected,
                    requestId,
                    string.Empty,
                    [new AgentContextReadDiagnostic { Cause = ex, Operation = "read-context" }]);
            }
        }

        private static AppResponses<RespuestaHistoricalContextResponseDto> ValidateRequest(
            RespuestaHistoricalContextRequestDto? request,
            string defaultDbAlias,
            int usuarioId,
            string requestId)
        {
            if (request == null)
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.InvalidRequest, requestId, "Request requerido", null);
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.MissingDefaultAlias, requestId, "DefaultDbAlias requerido", null);
            }

            if (usuarioId <= 0)
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.InvalidUsuario, requestId, "UsuarioId invalido", null);
            }

            if (!HasAnyFilter(request))
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.MissingFilters, requestId, "Debe enviar al menos un filtro", null);
            }

            if (request.MaxRespuestas.HasValue && request.MaxRespuestas.Value <= 0)
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.InvalidLimit, requestId, "maxRespuestas invalido", null);
            }

            if (request.MaxDocumentos.HasValue && request.MaxDocumentos.Value <= 0)
            {
                return Failure(RespuestaHistoricalContextErrorCatalog.InvalidLimit, requestId, "maxDocumentos invalido", null);
            }

            return Success(new RespuestaHistoricalContextResponseDto { RequestId = requestId }, "OK", requestId);
        }

        private static bool HasAnyFilter(RespuestaHistoricalContextRequestDto request)
        {
            return !string.IsNullOrWhiteSpace(request.TramiteDocumento)
                || !string.IsNullOrWhiteSpace(request.Radicado)
                || request.IdTareaWf.GetValueOrDefault() > 0
                || request.IdRespuestaRadicado.GetValueOrDefault() > 0;
        }

        private static bool IsOnlyTramiteDocumento(RespuestaHistoricalContextRequestDto request)
        {
            return !string.IsNullOrWhiteSpace(request.TramiteDocumento)
                && string.IsNullOrWhiteSpace(request.Radicado)
                && request.IdTareaWf.GetValueOrDefault() <= 0
                && request.IdRespuestaRadicado.GetValueOrDefault() <= 0;
        }

        private static RespuestaHistoricalContextQuery NormalizeQuery(RespuestaHistoricalContextRequestDto request)
        {
            var onlyTramite = IsOnlyTramiteDocumento(request);
            var maxRespuestas = Math.Min(request.MaxRespuestas ?? DefaultMaxRespuestas, onlyTramite ? TramiteOnlyMaxRespuestas : MaxRespuestas);
            var maxDocumentos = Math.Min(request.MaxDocumentos ?? DefaultMaxDocumentos, onlyTramite ? TramiteOnlyMaxDocumentos : MaxDocumentos);

            return new RespuestaHistoricalContextQuery
            {
                TramiteDocumento = request.TramiteDocumento?.Trim(),
                Radicado = request.Radicado?.Trim(),
                IdTareaWf = request.IdTareaWf,
                IdRespuestaRadicado = request.IdRespuestaRadicado,
                MaxRespuestas = maxRespuestas,
                MaxDocumentos = maxDocumentos,
                IncludeFailedDocuments = false
            };
        }

        private static RespuestaHistoricalContextResponseDto BuildBaseResponse(
            RespuestaHistoricalContextRequestDto request,
            RespuestaHistoricalContextQuery normalized,
            string requestId,
            IReadOnlyCollection<RespuestaHistoricalContextReadModel> contextRows)
        {
            var onlyTramite = IsOnlyTramiteDocumento(request);
            var response = new RespuestaHistoricalContextResponseDto
            {
                RequestId = requestId,
                ContextStatus = "empty",
                Limits = new RespuestaHistoricalContextLimitsDto
                {
                    MaxRespuestasSolicitado = request.MaxRespuestas ?? DefaultMaxRespuestas,
                    MaxRespuestasAplicado = normalized.MaxRespuestas,
                    MaxDocumentosSolicitado = request.MaxDocumentos ?? DefaultMaxDocumentos,
                    MaxDocumentosAplicado = normalized.MaxDocumentos,
                    Truncated = contextRows.Count >= normalized.MaxRespuestas
                },
                Clasificacion = new RespuestaHistoricalClassificationDto
                {
                    PosibleMalaClasificacion = contextRows.Any(x => x.PossibleMisclassification),
                    ClassificationConfidence = contextRows.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.ClassificationConfidence))?.ClassificationConfidence,
                    CandidateTramites = contextRows.SelectMany(ParseCandidateTramites).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                }
            };

            if (onlyTramite)
            {
                response.Warnings.Add("TRAMITE_DOCUMENTO se usa como clasificador por tipo de tramite, no como identificador unico del caso.");
                response.Warnings.Add("Se aplicaron limites estrictos por consulta basada solo en tramiteDocumento.");
            }

            return response;
        }

        private static RespuestaHistoricalContextItemDto MapContextItem(
            RespuestaHistoricalContextReadModel row,
            bool incluirResumen)
        {
            return new RespuestaHistoricalContextItemDto
            {
                SourceId = $"respuesta:{row.IdRespuestaRadicado}",
                IdRespuestaRadicado = row.IdRespuestaRadicado,
                TramiteDocumento = row.TramiteDocumento,
                Radicado = row.Radicado,
                IdTareaWf = row.IdTareaWf,
                FechaRespuesta = row.FechaRespuesta,
                Destinatario = row.Destinatario,
                AreaResponsable = row.AreaResponsable,
                UsuarioResponsable = row.UsuarioResponsable,
                ContextStatus = row.ContextStatus,
                QualityScore = row.QualityScore,
                CompletenessScore = row.CompletenessScore,
                FreshnessScore = row.FreshnessScore,
                SummaryText = incluirResumen ? row.SummaryText : null
            };
        }

        private static RespuestaHistoricalDocumentContextDto MapDocument(
            RespuestaHistoricalDocumentReadModel row,
            bool incluirResumen,
            bool incluirFragmentos, bool commonEnabled = false)
        {
            var fragmentos = incluirFragmentos ? ParseFragments(row.FragmentsJson, commonEnabled) : [];
            return new RespuestaHistoricalDocumentContextDto
            {
                SourceId = $"documento:{row.Id}",
                StableSourceId = row.StableSourceId,
                FragmentId = fragmentos.Count > 0 ? (commonEnabled ? PersistedFragmentId(row.FragmentsJson) : BuildFragmentId(row.StableSourceId, row.Id, 1)) : null,
                IdRespuestaRadicado = row.IdRespuestaRadicado,
                SourceType = row.SourceType,
                IdDocumento = row.IdDocumento,
                Gabinete = row.Gabinete,
                ExtractionStatus = row.ExtractionStatus,
                SummaryText = incluirResumen ? row.SummaryText : null,
                Fragmentos = fragmentos,
                PageCount = row.PageCount,
                FragmentCount = row.FragmentCount
            };
        }

        private static List<RespuestaHistoricalSourceDto> BuildSources(
            IReadOnlyCollection<RespuestaHistoricalContextItemDto> respuestas,
            IReadOnlyCollection<RespuestaHistoricalDocumentContextDto> documentos,
            bool truncated)
        {
            var sources = respuestas
                .Select(x => new RespuestaHistoricalSourceDto
                {
                    SourceId = x.SourceId,
                    StableSourceId = x.SourceId,
                    SourceType = "respuesta",
                    IdRespuestaRadicado = x.IdRespuestaRadicado,
                    Usage = "reference",
                    Truncated = truncated
                })
                .ToList();

            sources.AddRange(documentos.Select(x => new RespuestaHistoricalSourceDto
            {
                SourceId = x.SourceId,
                StableSourceId = string.IsNullOrWhiteSpace(x.StableSourceId) ? x.SourceId : x.StableSourceId,
                FragmentId = x.FragmentId,
                SourceType = string.IsNullOrWhiteSpace(x.SourceType) ? "documento" : x.SourceType,
                IdRespuestaRadicado = x.IdRespuestaRadicado,
                IdDocumento = x.IdDocumento,
                Usage = "reference",
                Truncated = truncated
            }));

            return sources;
        }

        private static string ResolveContextStatus(
            IReadOnlyCollection<RespuestaHistoricalContextReadModel> contextRows,
            IReadOnlyCollection<RespuestaHistoricalDocumentReadModel> documents)
        {
            if (contextRows.Count == 0)
            {
                return "empty";
            }

            if (contextRows.Any(x => string.Equals(x.ContextStatus, "failed", StringComparison.OrdinalIgnoreCase)))
            {
                return "partial";
            }

            if (contextRows.Any(x => string.Equals(x.ContextStatus, "stale", StringComparison.OrdinalIgnoreCase)))
            {
                return "stale";
            }

            if (documents.Any(x =>
                    string.Equals(x.ExtractionStatus, "pending", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(x.ExtractionStatus, "pending_ocr", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(x.ExtractionStatus, "unsupported", StringComparison.OrdinalIgnoreCase)))
            {
                return "partial";
            }

            return contextRows.Any(x => string.Equals(x.ContextStatus, "ready", StringComparison.OrdinalIgnoreCase))
                ? "ready"
                : "partial";
        }

        private static List<string> ParseCandidateTramites(RespuestaHistoricalContextReadModel row)
        {
            if (string.IsNullOrWhiteSpace(row.CandidateTramitesJson))
            {
                return [];
            }

            try
            {
                return JsonSerializer.Deserialize<List<string>>(row.CandidateTramitesJson) ?? [];
            }
            catch
            {
                return [];
            }
        }

        private static List<string> ParseFragments(string? fragmentsJson, bool structured = false)
        {
            if (string.IsNullOrWhiteSpace(fragmentsJson))
            {
                return [];
            }

            try
            {
                if (!structured) return JsonSerializer.Deserialize<List<string>>(fragmentsJson) ?? [];
                using var json = JsonDocument.Parse(fragmentsJson);
                var result = new List<string>();
                if (json.RootElement.ValueKind != JsonValueKind.Array) return result;
                foreach (var item in json.RootElement.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String) { result.Add(item.GetString()!); continue; }
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    foreach (var property in item.EnumerateObject())
                        if (property.Name.Equals("Text", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                            result.Add(property.Value.GetString()!);
                }
                return result;
            }
            catch
            {
                return [];
            }
        }

        private static string? PersistedFragmentId(string? value)
        {
            try {
                using var json = JsonDocument.Parse(value ?? "[]");
                if (json.RootElement.ValueKind != JsonValueKind.Array) return null;
                foreach (var item in json.RootElement.EnumerateArray())
                    if (item.ValueKind == JsonValueKind.Object)
                        foreach (var property in item.EnumerateObject())
                            if (property.Name.Equals("FragmentId", StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                                return property.Value.GetString();
            } catch (JsonException) { }
            return null;
        }

        private static string BuildFragmentId(string? stableSourceId, long id, int index)
        {
            var source = string.IsNullOrWhiteSpace(stableSourceId) ? $"documento:{id}" : stableSourceId.Trim();
            return $"{source}:fragment:{index}";
        }

        private static string BuildSafeFilterSummary(RespuestaHistoricalContextQuery query)
        {
            return $"tramiteDocumento={HasValue(query.TramiteDocumento)};radicado={HasValue(query.Radicado)};idTareaWf={query.IdTareaWf.GetValueOrDefault() > 0};idRespuestaRadicado={query.IdRespuestaRadicado.GetValueOrDefault() > 0};maxRespuestas={query.MaxRespuestas};maxDocumentos={query.MaxDocumentos}";
        }

        private static bool HasValue(string? value)
        {
            return !string.IsNullOrWhiteSpace(value);
        }

        private static AppResponses<RespuestaHistoricalContextResponseDto> Success(
            RespuestaHistoricalContextResponseDto data,
            string message,
            string requestId)
        {
            data.RequestId = string.IsNullOrWhiteSpace(data.RequestId) ? requestId : data.RequestId;
            return new AppResponses<RespuestaHistoricalContextResponseDto>
            {
                success = true,
                message = message,
                data = data,
                meta = new AppMeta { Status = data.ContextStatus, RequestId = requestId },
                errors = []
            };
        }

        private static AppResponses<RespuestaHistoricalContextResponseDto> Failure(
            string code,
            string requestId,
            string detail,
            object[]? upstreamErrors)
        {
            return RespuestaHistoricalContextErrorResponseFactory.Failure(code, requestId, detail, upstreamErrors);
        }
    }
}
