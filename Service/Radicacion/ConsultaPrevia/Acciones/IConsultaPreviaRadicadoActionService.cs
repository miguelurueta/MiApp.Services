using MiApp.DTOs.DTOs.Radicacion.ConsultaPrevia;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Acciones
{
    public interface IConsultaPreviaRadicadoActionService
    {
        /// <summary>Prepara una copia de lectura con IDs acreditados y sugerencias seguras; conserva el nombre de la interfaz existente.</summary>
        /// <param name="request">Solicitud de origen y plantilla destino, sin tablas físicas.</param>
        /// <param name="defaultDbAlias">Alias autenticado de todas las lecturas.</param>
        /// <param name="usuarioId">Actor positivo del contexto autenticado.</param>
        /// <param name="requestId">Correlación HTTP que se valida antes de responder o registrar.</param>
        /// <param name="cancellationToken">Cancelación propagada por las dependencias.</param>
        /// <returns>Preview compatible sin persistencia o error seguro del catálogo previo.</returns>
        Task<AppResponses<ConsultaPreviaRadicadoCopiarDatosResponseDto>> CopiarDatosAsync(
            ConsultaPreviaRadicadoCopiarDatosRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoAnexarExpedienteResponseDto>> AnexarExpedienteAsync(
            ConsultaPreviaRadicadoAnexarExpedienteRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken);

        Task<AppResponses<ConsultaPreviaRadicadoRelacionResponseDto>> RelacionarAsync(
            ConsultaPreviaRadicadoRelacionRequestDto request,
            string defaultDbAlias,
            long usuarioId,
            IReadOnlyCollection<string> permisos,
            string requestId,
            CancellationToken cancellationToken);
    }
}
