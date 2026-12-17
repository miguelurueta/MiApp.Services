namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Capacidades administrativas independientes para supervisar, configurar y operar procesamiento de almacenamiento.</summary>
public static class PermisosAdministrativosProcesamientoAlmacenamiento
{
    /// <summary>Permite consultar política, intenciones y operaciones del ámbito administrativo.</summary>
    public const string Consultar = "ADM_PROCESAMIENTO_ALMACENAMIENTO_CONSULTAR";

    /// <summary>Permite actualizar la política de procesamiento con su revisión y auditoría.</summary>
    public const string Configurar = "ADM_PROCESAMIENTO_ALMACENAMIENTO_CONFIGURAR";

    /// <summary>Permite pausar, reintentar, iniciar backfill y reanudar operaciones durables.</summary>
    public const string Operar = "ADM_PROCESAMIENTO_ALMACENAMIENTO_OPERAR";
}
