using MiApp.DTOs.DTOs.Email.Core;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email;

public interface IServiceDespachoCorreo
{
    Task<AppResponses<RespuestaEnvioCorreoDto>> SolicitarEnvioAsync(
        SolicitudEnvioCorreoDto solicitud, string defaultDbAlias, int idEmpresa,
        CancellationToken cancellationToken = default);
    Task<AppResponses<IReadOnlyList<RaEmailEstado>>> ConsultarEstadosAsync(
        string messageId, string defaultDbAlias, CancellationToken cancellationToken = default);
}
