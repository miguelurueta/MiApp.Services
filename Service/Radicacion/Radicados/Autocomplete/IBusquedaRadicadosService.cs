using MiApp.DTOs.DTOs.Radicacion.Radicados.Autocomplete;
using MiApp.DTOs.DTOs.Utilidades;
namespace MiApp.Services.Service.Radicacion.Radicados.Autocomplete;

/// <summary>Caso de uso independiente de búsqueda por consecutivo en la selección operativa.</summary>
public interface IBusquedaRadicadosService
{
    /// <summary>Valida selección y dirección antes de consultar sugerencias documentales acotadas.</summary>
    /// <param name="solicitud">Request nuevo de lectura; nulo produce error funcional.</param>
    /// <param name="aliasDa">Alias obtenido de claims autenticados.</param>
    /// <param name="usuarioId">Actor positivo compatible con el resolver existente.</param>
    /// <param name="requestId">Correlación HTTP normalizada.</param>
    /// <param name="cancellationToken">Cancelación propagada entre etapas.</param>
    /// <returns>Contrato v1 completo de éxito/fallo, sin alterar otras APIs.</returns>
    Task<AppResponses<ResultadoSugerenciasRadicadosDto>> BuscarSugerenciasRadicadosAsync(
        SolicitudSugerenciasRadicadosDto? solicitud, string aliasDa, int usuarioId, string? requestId, CancellationToken cancellationToken);
}
