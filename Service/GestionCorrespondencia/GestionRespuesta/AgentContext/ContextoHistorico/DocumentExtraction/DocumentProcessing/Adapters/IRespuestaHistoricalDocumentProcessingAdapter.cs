using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Requests;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Adapters
{
    public interface IRespuestaHistoricalDocumentProcessingAdapter
    {
        Task<RespuestaHistoricalDocumentProcessingResult> ProcessAsync(
            RespuestaHistoricalDocumentProcessingRequest request,
            CancellationToken cancellationToken = default);
    }
}
