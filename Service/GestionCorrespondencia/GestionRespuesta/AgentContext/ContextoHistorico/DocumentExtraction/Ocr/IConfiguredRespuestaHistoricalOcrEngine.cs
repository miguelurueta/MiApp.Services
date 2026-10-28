using MiApp.Services.Service.DocumentProcessing.Ocr.Configuration;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;

// Worker jobs retain their resolved profile. Executable locations and activation
// remain server settings; a job snapshot cannot enable an inactive runtime.
public interface IConfiguredRespuestaHistoricalOcrEngine : IRespuestaHistoricalOcrEngine
{
    Task<RespuestaHistoricalOcrResult> ExtractConfiguredAsync(RespuestaHistoricalOcrRequest request,
        OcrConfigurationSnapshot snapshot, CancellationToken token = default);
}
