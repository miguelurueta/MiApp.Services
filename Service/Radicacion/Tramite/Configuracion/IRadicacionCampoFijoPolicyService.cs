namespace MiApp.Services.Service.Radicacion.Tramite.Configuracion
{
    /// <summary>
    /// Resuelve politicas funcionales de campos fijos de radicacion.
    /// </summary>
    public interface IRadicacionCampoFijoPolicyService
    {
        /// <summary>
        /// Convierte un nombre tecnico o equivalente al nombre canonico configurado.
        /// </summary>
        /// <param name="nombreCampo">Nombre tecnico recibido.</param>
        /// <returns>Nombre canonico si existe politica; de lo contrario retorna el nombre recibido.</returns>
        string Canonicalizar(string nombreCampo);

        /// <summary>
        /// Obtiene el alias funcional de un campo fijo.
        /// </summary>
        /// <param name="nombreCampo">Nombre canonico o equivalente del campo.</param>
        /// <returns>Alias configurado o alias por defecto; si no hay politica retorna el nombre recibido.</returns>
        string ResolverAlias(string nombreCampo);

        /// <summary>
        /// Obtiene la longitud maxima funcional configurada para un campo fijo.
        /// </summary>
        /// <param name="nombreCampo">Nombre canonico o equivalente del campo.</param>
        /// <returns>Longitud funcional cuando existe politica valida; de lo contrario null.</returns>
        int? ResolverMaxLengthFuncional(string nombreCampo);

        /// <summary>
        /// Obtiene la longitud maxima funcional o un valor por defecto explicito.
        /// </summary>
        /// <param name="nombreCampo">Nombre canonico o equivalente del campo.</param>
        /// <param name="defaultMaxLength">Valor por defecto a usar si no hay politica valida.</param>
        /// <returns>Longitud funcional valida o el valor por defecto.</returns>
        int ResolverMaxLengthOrDefault(string nombreCampo, int defaultMaxLength);
    }
}
