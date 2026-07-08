using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Services.Service.DocumentProcessing.Core;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests
{
    public sealed class RespuestaHistoricalDocumentProcessingRequestFactory
    {
        public RespuestaHistoricalDocumentProcessingRequest FromDocumentIndex(
            RespuestaHistoricalDocumentIndexRecord record,
            RespuestaHistoricalDocumentExtractionOptions options,
            string? safePhysicalPath = null,
            string? sourceKind = null)
        {
            if (record == null)
            {
                throw new ArgumentNullException(nameof(record));
            }

            if (options == null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            var sourceType = !string.IsNullOrWhiteSpace(safePhysicalPath)
                ? DocumentProcessingSources.PhysicalPath
                : DocumentProcessingSources.StoredDocument;

            return new RespuestaHistoricalDocumentProcessingRequest
            {
                IdRespuestaRadicado = record.id_respuesta_radicado.GetValueOrDefault(),
                IdAnexoRespuesta = record.id_anexo_respuesta,
                OperationId = options.OperationId,
                StableSourceId = record.stable_source_id,
                SourceType = sourceType,
                Gabinete = record.gabinete,
                IdDocumento = record.id_documento,
                DefaultAlias = options.DefaultDbAlias,
                SafePhysicalPath = safePhysicalPath,
                SourceKind = sourceKind ?? record.source_type,
                UsuarioId = options.UsuarioId,
                RequestId = options.RequestId,
                Metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["id_respuesta_radicado"] = record.id_respuesta_radicado.GetValueOrDefault().ToString(),
                    ["stable_source_id"] = record.stable_source_id,
                    ["gabinete"] = record.gabinete,
                    ["id_documento"] = record.id_documento.ToString(),
                    ["source_kind"] = sourceKind ?? record.source_type ?? string.Empty,
                    ["request_id"] = options.RequestId,
                    ["operation_id"] = options.OperationId,
                    ["operationId"] = options.OperationId
                }
            };
        }

        public DocumentProcessingCreateRequest ToDocumentProcessingRequest(RespuestaHistoricalDocumentProcessingRequest request)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            var metadata = new Dictionary<string, string>(request.Metadata ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase)
            {
                ["id_respuesta_radicado"] = request.IdRespuestaRadicado.ToString(),
                ["stable_source_id"] = request.StableSourceId,
                ["operation_id"] = request.OperationId,
                ["operationId"] = request.OperationId,
                ["request_id"] = request.RequestId,
                ["source_kind"] = request.SourceKind ?? string.Empty
            };

            if (request.IdAnexoRespuesta.HasValue)
            {
                metadata["id_anexo_respuesta"] = request.IdAnexoRespuesta.Value.ToString();
            }

            var sourceType = NormalizeSourceType(request);
            var createRequest = new DocumentProcessingCreateRequest
            {
                Source = sourceType,
                StableSourceId = request.StableSourceId,
                RequestedOutput = new[] { "text", "manifest" },
                Priority = "normal",
                Metadata = metadata,
                DefaultDbAlias = request.DefaultAlias ?? string.Empty,
                UsuarioId = request.UsuarioId <= 0 ? null : request.UsuarioId,
                Usuario = request.UsuarioId <= 0 ? "system" : request.UsuarioId.ToString()
            };

            if (sourceType == DocumentProcessingSources.StoredDocument)
            {
                createRequest.StoredDocument = new StoredDocumentReference
                {
                    Gabinete = request.Gabinete ?? string.Empty,
                    IdDocumento = request.IdDocumento.GetValueOrDefault(),
                    Alias = request.DefaultAlias,
                    StableSourceId = request.StableSourceId
                };
            }
            else if (sourceType == DocumentProcessingSources.PhysicalPath)
            {
                createRequest.FilePath = request.SafePhysicalPath;
            }

            return createRequest;
        }

        private static string NormalizeSourceType(RespuestaHistoricalDocumentProcessingRequest request)
        {
            if (!string.IsNullOrWhiteSpace(request.SourceType))
            {
                return request.SourceType;
            }

            return !string.IsNullOrWhiteSpace(request.SafePhysicalPath)
                ? DocumentProcessingSources.PhysicalPath
                : DocumentProcessingSources.StoredDocument;
        }
    }
}
