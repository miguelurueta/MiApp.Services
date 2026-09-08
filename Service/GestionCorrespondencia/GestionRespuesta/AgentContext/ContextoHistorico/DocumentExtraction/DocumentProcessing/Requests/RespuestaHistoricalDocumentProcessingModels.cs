using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests
{
    public sealed class RespuestaHistoricalDocumentProcessingRequest
    {
        public long IdRespuestaRadicado { get; set; }
        public long? IdAnexoRespuesta { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public string SourceType { get; set; } = string.Empty;
        public string? Gabinete { get; set; }
        public long? IdDocumento { get; set; }
        public string? DefaultAlias { get; set; }
        public string? SafePhysicalPath { get; set; }
        public string? SourceKind { get; set; }
        public int UsuarioId { get; set; }
        public string RequestId { get; set; } = string.Empty;
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class RespuestaHistoricalDocumentProcessingResult
    {
        public bool Success { get; set; }
        public long IdRespuestaRadicado { get; set; }
        public long? IdAnexoRespuesta { get; set; }
        public string StableSourceId { get; set; } = string.Empty;
        public long? DocprocJobId { get; set; }
        public string? ProcessorType { get; set; }
        public long? ProcessorJobId { get; set; }
        public string NormalizedStatus { get; set; } = RespuestaHistoricalDocumentExtractionStatuses.Failed;
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
        public string? OriginalStatus { get; set; }
        public string? ExtractedText { get; set; }
        public IReadOnlyList<RespuestaHistoricalDocumentProcessingArtifactRef> Artifacts { get; set; } = Array.Empty<RespuestaHistoricalDocumentProcessingArtifactRef>();
    }

    public sealed class RespuestaHistoricalDocumentProcessingArtifactRef
    {
        public long? DocprocArtifactId { get; set; }
        public string ArtifactType { get; set; } = string.Empty;
        public string? LogicalRef { get; set; }
        public string? ArtifactHash { get; set; }
        public ulong? SizeBytes { get; set; }
        public string? MimeType { get; set; }
        public string? ArtifactPath { get; set; }
    }
}
