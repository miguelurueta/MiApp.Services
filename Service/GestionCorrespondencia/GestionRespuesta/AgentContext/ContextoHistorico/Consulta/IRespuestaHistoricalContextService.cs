using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Consulta
{
    public interface IRespuestaHistoricalContextService
    {
        Task<AppResponses<RespuestaHistoricalContextResponseDto>> GetContextAsync(
            RespuestaHistoricalContextRequestDto? request,
            string defaultDbAlias,
            int usuarioId,
            string requestId);
    }
}
