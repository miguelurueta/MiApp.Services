using System.Runtime.CompilerServices;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Descubre journals bajo ubicaciones acreditadas sin interpretar sus rutas como autoridad.</summary>
public interface IExploradorManifiestosTipologia
{
    /// <summary>Enumera solo JSON activos propios, rechazando enlaces y archivos operativos no acreditables.</summary>
    /// <param name="ubicacion">Carpeta canónica obtenida desde configuración SQL.</param>
    /// <param name="cancelacion">Cancela un barrido acotado por el llamador sin declarar que terminó.</param>
    /// <returns>Candidatos no autorizados todavía; deben releerse bajo bloqueo y contrastarse con SQL.</returns>
    IAsyncEnumerable<CandidatoRecuperacionTipologia> ExplorarManifiestosPendientesAsync(UbicacionRecuperacionTipologia ubicacion, CancellationToken cancelacion);
}

/// <summary>Lee incrementalmente material propio; no crea índices ni modifica XML.</summary>
public sealed class ExploradorManifiestosTipologia : IExploradorManifiestosTipologia
{
    /// <summary>Descubre registros propios en el primer nivel del disco XML, sin seguir enlaces ni buscar en carpetas ajenas.</summary>
    /// <param name="ubicacion">Ubicación del servidor, no un campo del manifiesto.</param>
    /// <param name="cancelacion">Cancelación del recorrido; se propaga al consumidor.</param>
    /// <returns>Referencias con JSON estructuralmente válido, aún pendientes de acreditación SQL.</returns>
    public async IAsyncEnumerable<CandidatoRecuperacionTipologia> ExplorarManifiestosPendientesAsync(
        UbicacionRecuperacionTipologia ubicacion, [EnumeratorCancellation] CancellationToken cancelacion)
    {
        if (!Path.IsPathFullyQualified(ubicacion.DirectorioXml)) throw new IOException("TIPDOC_ROOT_INVALID");
        var ausente = false;
        try { ausente = (File.GetAttributes(ubicacion.DirectorioXml) & FileAttributes.Directory) == 0; }
        catch (DirectoryNotFoundException) { ausente = true; }
        catch (FileNotFoundException) { ausente = true; }
        if (ausente) yield break;
        ProteccionArchivosTipologia.ValidarAscendenciaFisica(ubicacion.DirectorioXml);
        foreach (var directorio in Directory.EnumerateDirectories(ubicacion.DirectorioXml, ".tipdoc-actualizacion-*", SearchOption.TopDirectoryOnly))
        {
            cancelacion.ThrowIfCancellationRequested();
            ProteccionArchivosTipologia.ValidarAscendenciaFisica(directorio);
            foreach (var ruta in Directory.EnumerateFiles(directorio, "*.json", SearchOption.TopDirectoryOnly))
            {
                cancelacion.ThrowIfCancellationRequested();
                ManifiestoRecuperacionTipologia? manifiesto = null;
                try { manifiesto = SesionRegistroDurableTipologia.LeerManifiestoProtegido(ruta); }
                catch (FileNotFoundException) when (File.Exists(Path.ChangeExtension(ruta, ".finalizada"))) { }
                if (manifiesto is null) continue;
                if (manifiesto.Identidad.IdOperacion == Guid.Empty || Path.GetFileName(ruta) != manifiesto.Identidad.IdOperacion.ToString("N") + ".json")
                    throw new IOException("TIPDOC_MANIFEST_NAME_INVALID");
                yield return new(ruta, manifiesto);
                await Task.Yield();
            }
        }
    }
}
