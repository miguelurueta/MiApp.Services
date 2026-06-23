using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Consulta
{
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
