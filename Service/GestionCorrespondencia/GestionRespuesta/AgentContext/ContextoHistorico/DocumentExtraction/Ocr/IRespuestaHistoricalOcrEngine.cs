namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr
{
    public interface IRespuestaHistoricalOcrEngine
    {
        Task<RespuestaHistoricalOcrResult> ExtractAsync(
            RespuestaHistoricalOcrRequest request,
            CancellationToken cancellationToken = default);
    }
}
