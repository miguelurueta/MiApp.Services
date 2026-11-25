using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Prepara las variantes internas después de acreditar contexto, acceso y restricciones en el caso de uso.</summary>
public interface IPlanificadorMutacionTipologiaDocumental
{
    /// <summary>Aplica en gabinete e inventario la clasificación completa de una regla WF/RA ya acreditada.</summary>
    /// <param name="anterior">Identidad y valores actuales de ambos registros existentes.</param>
    /// <param name="regla">Regla única resuelta por trámite/dirección, con PK interna y clasificación.</param>
    /// <returns>Delta SQL de aplicación; la misma asignación HTTP aún exige validar índice/XML y restricciones.</returns>
    PlanMutacionTipologiaDocumental PrepararAsignacionWorkflowRadicacion(
        EstadoDocumentoActualizacionTipologia anterior, ReglaTipologiaAcreditada regla);

    /// <summary>Retira exclusivamente ID/descripción de tipología, conservando cada clasificación previa.</summary>
    /// <param name="anterior">Identidad y clasificación leídas de cada registro, sin asumir que coinciden entre sí.</param>
    /// <param name="exigeTipologia">Política 0/1 acreditada por el lector; no un false obtenido por defecto.</param>
    /// <returns>Delta de retirada condicionado a la política verificada.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">La política exige tipología.</exception>
    PlanMutacionTipologiaDocumental PrepararRetiradaTipologia(
        EstadoDocumentoActualizacionTipologia anterior, bool exigeTipologia);

    /// <summary>Prepara la variante común para consumidores futuros que conservan clasificación.</summary>
    /// <param name="anterior">Valores reales de los registros existentes y acreditados.</param>
    /// <param name="idTipologia">Identidad positiva de catálogo previamente acreditada por el consumidor interno.</param>
    /// <param name="descripcion">Descripción de ese catálogo, nunca texto de una petición del cliente.</param>
    /// <returns>Delta de solo tipología; este método no publica APIs de Producción/Migración.</returns>
    PlanMutacionTipologiaDocumental PrepararCambioSoloTipologia(
        EstadoDocumentoActualizacionTipologia anterior, long idTipologia, string descripcion);
}

/// <summary>Separa los efectos de las variantes y conserva valores anteriores exactos para auditoría/recuperación.</summary>
public sealed class PlanificadorMutacionTipologiaDocumental : IPlanificadorMutacionTipologiaDocumental
{
    /// <summary>Genera la clasificación de la regla, conservando la ausencia física de NOMBREAREA en gabinetes que no la almacenan.</summary>
    /// <param name="anterior">Documento e inventario acreditados por sus lectores transaccionales.</param>
    /// <param name="regla">Regla única acreditada con clasificación y nombres del servidor.</param>
    /// <returns>Delta de ambas representaciones SQL, preservando la identidad interna de la regla.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">La regla recibida no contiene un destino válido.</exception>
    public PlanMutacionTipologiaDocumental PrepararAsignacionWorkflowRadicacion(
        EstadoDocumentoActualizacionTipologia anterior, ReglaTipologiaAcreditada regla)
    {
        if (regla is null || regla.IdRegla <= 0 || regla.Clasificacion is null
            || regla.Clasificacion.IdArea is not > 0 || regla.Clasificacion.IdSerie is not > 0
            || regla.Clasificacion.IdTipologiaDocumental is not > 0
            || string.IsNullOrWhiteSpace(regla.Clasificacion.NombreArea)
            || string.IsNullOrWhiteSpace(regla.Clasificacion.NombreSerie)
            || string.IsNullOrWhiteSpace(regla.Clasificacion.DescripcionTipologia))
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-CONFIGURATION-INVALID", "planning", "PrepararAsignacionWorkflowRadicacion");
        ValidarEstadoDocumento(anterior);
        var destinoGabinete = anterior.GabineteIncluyeNombreArea ? regla.Clasificacion : regla.Clasificacion with { NombreArea = null };
        return CrearPlanMutacion(anterior, destinoGabinete, regla.Clasificacion,
            ModoMutacionTipologiaDocumental.AplicarClasificacionRegla, regla.IdRegla);
    }

    /// <summary>Conserva la clasificación propia de cada registro y quita solo sus dos valores de tipología.</summary>
    /// <param name="anterior">Estado real, sin sustituir una clasificación por la otra.</param>
    /// <param name="exigeTipologia">Resultado acreditado de la política vigente.</param>
    /// <returns>Delta de retirada sin reclasificación.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Retirada prohibida o registros no acreditados.</exception>
    public PlanMutacionTipologiaDocumental PrepararRetiradaTipologia(
        EstadoDocumentoActualizacionTipologia anterior, bool exigeTipologia)
    {
        if (exigeTipologia)
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-TYPOLOGY-REQUIRED", "planning", "PrepararRetiradaTipologia");
        ValidarEstadoDocumento(anterior);
        return CrearPlanMutacion(anterior,
            anterior.Gabinete with { IdTipologiaDocumental = null, DescripcionTipologia = null },
            anterior.Inventario with { IdTipologiaDocumental = null, DescripcionTipologia = null },
            ModoMutacionTipologiaDocumental.RetirarTipologia, null);
    }

    /// <summary>Prepara una variante interna de solo tipología sin aplicar clasificación de una regla WF/RA.</summary>
    /// <param name="anterior">Estado real de documento e inventario.</param>
    /// <param name="idTipologia">Identidad positiva acreditada por el caso de uso consumidor.</param>
    /// <param name="descripcion">Descripción real del catálogo acreditado.</param>
    /// <returns>Delta que conserva área/serie/subserie y todos sus nombres en cada representación.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Selección o estado internos no válidos.</exception>
    public PlanMutacionTipologiaDocumental PrepararCambioSoloTipologia(
        EstadoDocumentoActualizacionTipologia anterior, long idTipologia, string descripcion)
    {
        if (idTipologia <= 0 || string.IsNullOrWhiteSpace(descripcion))
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-CONFIGURATION-INVALID", "planning", "PrepararCambioSoloTipologia");
        ValidarEstadoDocumento(anterior);
        return CrearPlanMutacion(anterior,
            anterior.Gabinete with { IdTipologiaDocumental = idTipologia, DescripcionTipologia = descripcion },
            anterior.Inventario with { IdTipologiaDocumental = idTipologia, DescripcionTipologia = descripcion },
            ModoMutacionTipologiaDocumental.CambiarSoloTipologia, null);
    }

    /// <summary>Calcula igualdad completa de las representaciones SQL sin declararla éxito HTTP o igualdad del XML.</summary>
    /// <param name="anterior">Estado acreditado que se conservará para auditoría.</param>
    /// <param name="gabinete">Destino previsto para gabinete.</param>
    /// <param name="inventario">Destino previsto para inventario.</param>
    /// <param name="modo">Variante elegida por la función del servidor.</param>
    /// <param name="idRegla">PK interna solo cuando se aplica clasificación WF/RA.</param>
    /// <returns>Plan inmutable cuyo indicador compara todos los valores afectados.</returns>
    private static PlanMutacionTipologiaDocumental CrearPlanMutacion(EstadoDocumentoActualizacionTipologia anterior,
        ClasificacionActualizacionTipologia gabinete, ClasificacionActualizacionTipologia inventario,
        ModoMutacionTipologiaDocumental modo, long? idRegla)
    {
        ValidarEstadoDocumento(anterior);
        return new()
        {
            Anterior = anterior, GabineteDestino = gabinete, InventarioDestino = inventario, Modo = modo, IdRegla = idRegla,
            RequiereCambioSql = anterior.Gabinete != gabinete || anterior.Inventario != inventario
        };
    }

    /// <summary>Impide planificar con identidades o representaciones ausentes; no reemplaza los lectores de existencia.</summary>
    /// <param name="estado">Estado acreditado que recibe el planificador interno.</param>
    /// <exception cref="FalloActualizacionTipologiaException">Falta la identidad de documento/inventario o una representación.</exception>
    private static void ValidarEstadoDocumento(EstadoDocumentoActualizacionTipologia estado)
    {
        if (estado is null || estado.IdDocumento <= 0 || estado.IdRegistroProduccionDocumental <= 0
            || string.IsNullOrWhiteSpace(estado.NombreGabinete) || estado.Gabinete is null || estado.Inventario is null)
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-INVENTORY-INVALID", "planning", "ValidarEstadoDocumento");
    }
}
