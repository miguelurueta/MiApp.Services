using System.Text.Json;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico
{
    public interface IRespuestaHistoricalContextService
    {
        Task<AppResponses<RespuestaHistoricalContextResponseDto>> GetContextAsync(
            RespuestaHistoricalContextRequestDto? request,
            string defaultDbAlias,
            int usuarioId,
            string requestId);
    }

    public sealed class RespuestaHistoricalContextService : IRespuestaHistoricalContextService
    {
        private const int DefaultMaxRespuestas = 10;
        private const int DefaultMaxDocumentos = 20;
        private const int MaxRespuestas = 25;
        private const int MaxDocumentos = 50;
        private const int TramiteOnlyMaxRespuestas = 5;
        private const int TramiteOnlyMaxDocumentos = 10;

        private readonly IRespuestaHistoricalContextReadRepository _repository;
        private readonly ILogger<RespuestaHistoricalContextService> _logger;

        public RespuestaHistoricalContextService(
            IRespuestaHistoricalContextReadRepository repository,
            ILogger<RespuestaHistoricalContextService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<RespuestaHistoricalContextResponseDto>> GetContextAsync(
            RespuestaHistoricalContextRequestDto? request,
            string defaultDbAlias,
            int usuarioId,
            string requestId)
        {
            var startedAt = DateTime.UtcNow;
            try
            {
                var validation = ValidateRequest(request, defaultDbAlias, requestId);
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
                response.Respuestas = contextRows.Select(MapContextItem).ToList();
                response.Documentos = documents.Select(x => MapDocument(x, request!.IncluirFragmentos)).ToList();
                response.SourceCoverage.RespuestasEncontradas = response.Respuestas.Count;
                response.SourceCoverage.DocumentosEncontrados = response.Documentos.Count;
                response.SourceCoverage.DocumentosPendientes = documents.Count(x =>
                    string.Equals(x.ExtractionStatus, "pending", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(x.ExtractionStatus, "pending_ocr", StringComparison.OrdinalIgnoreCase));
                response.SourceCoverage.DocumentosFallidos = documents.Count(x =>
                    string.Equals(x.ExtractionStatus, "failed", StringComparison.OrdinalIgnoreCase));
                response.SourceCoverage.UsaSoloReadModel = true;
                response.ContextStatus = ResolveContextStatus(contextRows, documents);

                if (!request.IncluirUrlsTemporales)
                {
                    response.Warnings.Add("No se devuelven URLs temporales, bytes ni paths fisicos como evidencia para IA.");
                }

                response.Warnings.Add("El historico es referencia institucional y no prueba los hechos del caso actual.");

                _logger.LogInformation(
                    "RespuestaHistoricalContextService requestId={RequestId} usuarioId={UsuarioId} alias={Alias} status={Status} respuestas={Respuestas} documentos={Documentos} durationMs={DurationMs}",
                    requestId,
                    usuarioId,
                    defaultDbAlias,
                    response.ContextStatus,
                    response.Respuestas.Count,
                    response.Documentos.Count,
                    (DateTime.UtcNow - startedAt).TotalMilliseconds);

                return Success(response, "OK", requestId);
            }
            catch (Exception ex)
            {
                return Failure(
                    RespuestaHistoricalContextErrorCatalog.Unexpected,
                    requestId,
                    RespuestaHistoricalContextErrorResponseFactory.Sanitize(ex.Message),
                    null);
            }
        }

        private static AppResponses<RespuestaHistoricalContextResponseDto> ValidateRequest(
            RespuestaHistoricalContextRequestDto? request,
            string defaultDbAlias,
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

        private static RespuestaHistoricalContextItemDto MapContextItem(RespuestaHistoricalContextReadModel row)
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
                SummaryText = row.SummaryText
            };
        }

        private static RespuestaHistoricalDocumentContextDto MapDocument(
            RespuestaHistoricalDocumentReadModel row,
            bool incluirFragmentos)
        {
            return new RespuestaHistoricalDocumentContextDto
            {
                SourceId = $"documento:{row.Id}",
                StableSourceId = row.StableSourceId,
                FragmentId = null,
                IdRespuestaRadicado = row.IdRespuestaRadicado,
                SourceType = row.SourceType,
                IdDocumento = row.IdDocumento,
                Gabinete = row.Gabinete,
                ExtractionStatus = row.ExtractionStatus,
                SummaryText = row.SummaryText,
                Fragmentos = incluirFragmentos ? ParseFragments(row.FragmentsJson) : [],
                PageCount = row.PageCount,
                FragmentCount = row.FragmentCount
            };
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
                return "failed";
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

        private static List<string> ParseFragments(string? fragmentsJson)
        {
            if (string.IsNullOrWhiteSpace(fragmentsJson))
            {
                return [];
            }

            try
            {
                return JsonSerializer.Deserialize<List<string>>(fragmentsJson) ?? [];
            }
            catch
            {
                return [];
            }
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

    public static class RespuestaHistoricalContextErrorCatalog
    {
        public const string InvalidRequest = "CTX_HIST_INVALID_REQUEST";
        public const string MissingDefaultAlias = "CTX_HIST_DEFAULT_ALIAS_REQUIRED";
        public const string MissingFilters = "CTX_HIST_FILTER_REQUIRED";
        public const string InvalidLimit = "CTX_HIST_INVALID_LIMIT";
        public const string RepositoryFailed = "CTX_HIST_REPOSITORY_FAILED";
        public const string Unexpected = "CTX_HIST_UNEXPECTED";

        public static RespuestaHistoricalContextErrorDescriptor Resolve(string code)
        {
            return code switch
            {
                InvalidRequest => new(code, "Validation", "Request invalido", "Revise los datos enviados.", 400, "invalid"),
                MissingDefaultAlias => new(code, "Validation", "DefaultDbAlias requerido", "No fue posible identificar la empresa de trabajo.", 400, "invalid"),
                MissingFilters => new(code, "Validation", "Debe enviar al menos un filtro", "Ingrese radicado, tarea, respuesta o tramite.", 400, "invalid"),
                InvalidLimit => new(code, "Validation", "Limite invalido", "Revise los limites de respuestas y documentos.", 400, "invalid"),
                RepositoryFailed => new(code, "Repository", "Error consultando read model", "No fue posible consultar el contexto historico.", 500, "error"),
                _ => new(Unexpected, "Exception", "Error inesperado", "No fue posible consultar el contexto historico.", 500, "error")
            };
        }
    }

    public sealed record RespuestaHistoricalContextErrorDescriptor(
        string Code,
        string Type,
        string TechnicalMessage,
        string UserMessage,
        int HttpStatus,
        string MetaStatus);

    public static class RespuestaHistoricalContextErrorResponseFactory
    {
        public static AppResponses<RespuestaHistoricalContextResponseDto> Failure(
            string code,
            string requestId,
            string detail,
            object[]? upstreamErrors)
        {
            var descriptor = RespuestaHistoricalContextErrorCatalog.Resolve(code);
            var sanitized = Sanitize(detail);
            return new AppResponses<RespuestaHistoricalContextResponseDto>
            {
                success = false,
                message = $"{descriptor.TechnicalMessage}. Code={descriptor.Code}. RequestId={requestId}",
                data = new RespuestaHistoricalContextResponseDto
                {
                    RequestId = requestId,
                    ContextStatus = "failed",
                    DatosFaltantes = [descriptor.UserMessage]
                },
                meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = requestId },
                errors =
                [
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Message = sanitized,
                        UserMessage = descriptor.UserMessage,
                        Field = "contextoHistorico"
                    }
                ]
            };
        }

        public static string Sanitize(string? detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return "Detalle no disponible";
            }

            var value = detail.Replace("\\", "/");
            if (value.Contains("password", StringComparison.OrdinalIgnoreCase)
                || value.Contains("token", StringComparison.OrdinalIgnoreCase)
                || value.Contains("connection string", StringComparison.OrdinalIgnoreCase)
                || value.Contains("SELECT ", StringComparison.OrdinalIgnoreCase)
                || value.Contains("INSERT ", StringComparison.OrdinalIgnoreCase)
                || value.Contains("UPDATE ", StringComparison.OrdinalIgnoreCase)
                || value.Contains("DELETE ", StringComparison.OrdinalIgnoreCase))
            {
                return "Detalle tecnico sanitizado";
            }

            return value.Length > 500 ? value[..500] : value;
        }
    }
}
