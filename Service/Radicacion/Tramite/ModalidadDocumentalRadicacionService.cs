using MiApp.DTOs.DTOs.Radicacion.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite;

public sealed partial class RegistrarRadicacionEntranteService
{
    /// <summary>
    /// Determina Nuevo, Anexo o Relacionado a partir de vínculos ya validados en el alias autenticado.
    /// Conserva la precedencia de relacionados cuando coexisten con un expediente, sin alterar Interna/Externa.
    /// </summary>
    /// <param name="idExpedienteValidado">Identidad positiva del expediente validado o cero cuando su ausencia es válida.</param>
    /// <param name="tieneRadicadosRelacionadosValidados">Indica si quedaron referencias documentales existentes y coherentes tras su validación.</param>
    /// <returns>Modalidad documental canónica independiente del módulo funcional que selecciona la configuración.</returns>
    private static TipoPlantillaRadicadoDto ResolverModalidadDocumentalDesdeRelacionesValidadas(
        int idExpedienteValidado, bool tieneRadicadosRelacionadosValidados)
    {
        var idModalidad = tieneRadicadosRelacionadosValidados ? 3 : idExpedienteValidado > 0 ? 2 : 1;
        return new TipoPlantillaRadicadoDto
        {
            IdTipoPlantillaRdicado = idModalidad,
            TipoPlantillaRadicado = idModalidad switch { 3 => "RELACIONADO", 2 => "ANEXO", _ => "NUEVO" }
        };
    }
}
