using MiApp.DTOs.DTOs.Radicacion.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite;

/// <summary>Proyecta hechos persistidos en el contexto documental compartido sin consultas ni efectos de negocio.</summary>
internal static class ContextoDocumentalRadicacionMapper
{
    /// <summary>Construye el contexto de un trámite con su identidad concreta y dirección persistida, sin suplir datos ausentes.</summary>
    /// <param name="idTramite">Clave del trámite persistida en el estado, distinta de su clasificación.</param>
    /// <param name="direccionPersistida">Uno para entrante, dos para saliente; otro valor conserva dirección nula.</param>
    /// <param name="idGabinete">Identidad del gabinete configurado, cuando existe.</param>
    /// <param name="nombreGabinete">Nombre de gabinete confirmado por backend.</param>
    /// <param name="nombreTramite">Nombre backend del trámite.</param>
    /// <param name="utilizaPendientes">Indica si la plantilla permite el estado pendiente.</param>
    /// <param name="rutaEfectiva">Ruta acreditada de la tarea; nunca se sustituye por la ruta configurada.</param>
    /// <param name="rutaConfigurada">Ruta declarada por el trámite, distinta de la ruta efectiva.</param>
    /// <returns>Contexto sin ID positivo ni dirección inventados cuando falta configuración.</returns>
    internal static RadicacionPendienteContextoDocumentalDto CrearContextoDocumental(
        long? idTramite, int? direccionPersistida, long? idGabinete, string? nombreGabinete,
        string? nombreTramite, bool utilizaPendientes, int? rutaEfectiva = null, int? rutaConfigurada = null)
        => new()
        {
            IdTipoTramite = idTramite > 0 ? idTramite : null,
            TipoPlantillaTramite = direccionPersistida switch
            {
                1 => "RADICACION ENTRANTE",
                2 => "RADICACION SALIENTE",
                _ => null
            },
            IdGabinete = idGabinete,
            NombreGabinete = nombreGabinete,
            NombreTramite = nombreTramite,
            UtilEstadoPendienteRad = utilizaPendientes,
            IdRutaWorkflow = rutaEfectiva,
            IdRutaWorkflowConfigurada = rutaConfigurada > 0 ? rutaConfigurada : null
        };
}
