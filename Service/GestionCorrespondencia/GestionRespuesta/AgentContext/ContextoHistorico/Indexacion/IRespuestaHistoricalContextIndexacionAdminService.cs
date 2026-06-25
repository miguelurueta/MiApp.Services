using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Indexacion
{
    public interface IRespuestaHistoricalContextIndexacionAdminService
    {
        Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> StartBackfillAsync(
            RespuestaHistoricalBackfillRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context);

        Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> ReindexAsync(
            RespuestaHistoricalReindexRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context);

        Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> ReconcileAsync(
            RespuestaHistoricalReconcileRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context);

        Task<AppResponses<RespuestaHistoricalIndexacionStatusResponseDto>> GetStatusAsync(
            RespuestaHistoricalIndexacionAdminContext context,
            RespuestaHistoricalIndexacionStatusRequestDto? request = null);

        Task<AppResponses<RespuestaHistoricalIndexacionOperationResponseDto>> RetryFailedAsync(
            RespuestaHistoricalRetryFailedRequestDto request,
            RespuestaHistoricalIndexacionAdminContext context);
    }

    public sealed class RespuestaHistoricalIndexacionAdminContext
    {
        public string RequestId { get; set; } = string.Empty;
        public string DefaultDbAlias { get; set; } = string.Empty;
        public int UsuarioId { get; set; }
        public string? UserName { get; set; }
    }
}
