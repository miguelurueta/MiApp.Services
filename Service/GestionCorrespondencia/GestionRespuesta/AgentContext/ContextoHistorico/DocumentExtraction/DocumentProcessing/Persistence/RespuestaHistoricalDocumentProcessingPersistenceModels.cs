using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Persistence
{
    public sealed class RespuestaHistoricalDocumentProcessingPersistenceRequest
    {
        public long IdRespuestaRadicado { get; set; }
        public long? IdAnexoRespuesta { get; set; }
        public long? DocumentContextId { get; set; }
        public string OperationId { get; set; } = string.Empty;
        public string StableSourceId { get; set; } = string.Empty;
        public long? DocprocJobId { get; set; }
        public string? ProcessorType { get; set; }
        public long? ProcessorJobId { get; set; }
        public string DocumentProcessingStatus { get; set; } = string.Empty;
        public string? ExtractedText { get; set; }
        public IReadOnlyList<RespuestaHistoricalDocumentProcessingArtifactRef> Artifacts { get; set; } = [];
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
        public int UsuarioId { get; set; }
        public string RequestId { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
        public int FragmentMaxChars { get; set; } = 2_000;
        public int MaxFragments { get; set; } = 80;
        public Dictionary<string, string>? Metadata { get; set; }
    }

    public sealed class RespuestaHistoricalDocumentProcessingPersistenceResult
    {
        public bool Success { get; set; }
        public long? DocumentContextId { get; set; }
        public string ExtractionStatus { get; set; } = string.Empty;
        public int FragmentCount { get; set; }
        public bool ContextSummaryUpdated { get; set; }
        public string? ErrorCode { get; set; }
        public string? UserMessage { get; set; }
    }

    public sealed class RespuestaHistoricalDocumentFragmentQualityResult
    {
        public bool IsAccepted { get; set; }
        public string? RejectionCode { get; set; }
        public string? RejectionReason { get; set; }
        public int TextLength { get; set; }
        public decimal? InvalidCharacterRatio { get; set; }
        public bool LooksBinary { get; set; }
    }

    internal sealed class RespuestaHistoricalDocumentProcessingFragment
    {
        public string FragmentId { get; set; } = string.Empty;
        public string FragmentHash { get; set; } = string.Empty;
        public int Sequence { get; set; }
        public string Text { get; set; } = string.Empty;
    }
}
