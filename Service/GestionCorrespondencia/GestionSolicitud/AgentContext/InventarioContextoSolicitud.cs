using System.Globalization;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using System.Text.Json.Serialization;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Inventario interno acreditado durante la consulta existente; no forma parte del contrato HTTP.</summary>
/// <param name="Gabinete">Gabinete canónico autorizado.</param>
/// <param name="Radicado">Relación efectiva acreditada por el resolutor.</param>
/// <param name="Origen">Origen RA, WF o respuesta ya comprobado.</param>
/// <param name="Documentos">Identificadores documentales autorizados antes de limitar la salida pública.</param>
/// <param name="Completo">True solo tras listado completo sin truncamiento.</param>
/// <param name="Tipo">Tipo de Radicación efectivo, cuando existe.</param>
/// <param name="IdRutaWorkflow">Ruta persistida del contexto o null.</param>
/// <param name="IdTareaWorkflow">Tarea persistida del contexto o null.</param>
/// <param name="IdRespuestaRadicado">Referencia opcional acreditada de ra_respuesta_radicado.</param>
internal sealed record InventarioContextoSolicitud(string Gabinete, string Radicado, string Origen, IReadOnlyList<long> Documentos,
    bool Completo, string? Tipo, int? IdRutaWorkflow, long? IdTareaWorkflow, long? IdRespuestaRadicado)
{
    /// <summary>Conserva la identidad por actor de SCRUM-433 para que preparación y lectura consulten el mismo contexto.</summary>
    /// <param name="usuarioDocumental">Identificador DocuArchi positivo ya autenticado por el consumidor.</param>
    /// <returns>Identidad opaca estable, independiente de la versión o extracción documental.</returns>
    internal string ObtenerIdentidadContexto(long usuarioDocumental) =>
        StorageProcessingCanonicalIdentity.Encode("solicitud-index-context-v1", Origen, Gabinete, Radicado, Tipo,
            IdRutaWorkflow?.ToString(CultureInfo.InvariantCulture), IdTareaWorkflow?.ToString(CultureInfo.InvariantCulture),
            usuarioDocumental.ToString(CultureInfo.InvariantCulture),
            Origen == "GESTION_RESPUESTA" ? IdRespuestaRadicado?.ToString(CultureInfo.InvariantCulture) : null).Digest;
}

/// <summary>Conserva el mismo envelope público y transporta el inventario exclusivamente dentro de Services.</summary>
internal sealed class ResultadoConsultaConInventario : AppResponses<SolicitudDocumentalContextResponseDto>
{
    /// <summary>Inventario del caso de uso; nunca se serializa en la respuesta HTTP.</summary>
    [JsonIgnore] public InventarioContextoSolicitud Inventario { get; init; } = null!;
}

/// <summary>Conserva causa interna disponible sin añadir campos al JSON público.</summary>
internal sealed class ResultadoConsultaConCausa : AppResponses<SolicitudDocumentalContextResponseDto>
{
    /// <summary>Causa original disponible exclusivamente dentro del proceso.</summary>
    [JsonIgnore] public Exception? Causa { get; init; }
}
