using MiApp.DTOs.DTOs.Email.Queue;

namespace MiApp.Services.Service.Email.Queue;

/// <summary>Contrato compartido con EMAIL-05; no representa un broker implementado.</summary>
public interface IServicioColaCorreo
{
    /// <summary>Publica en correo.enviar.v1. Propaga fallos y cancelacion; no garantiza entrega unica.</summary>
    Task PublicarAsync(EmailQueueMessageV1 mensaje, CancellationToken ct);
}
