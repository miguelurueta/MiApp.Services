namespace MiApp.Services.Service.Radicacion.Tramite.Configuracion
{
    /// <summary>
    /// Opciones de configuracion para politicas funcionales de campos fijos de radicacion.
    /// </summary>
    public sealed class RadicacionCamposFijosOptions : Dictionary<string, RadicacionCampoFijoOptions>
    {
    }

    /// <summary>
    /// Define alias, equivalentes y longitud funcional de un campo fijo de radicacion.
    /// </summary>
    public sealed class RadicacionCampoFijoOptions
    {
        /// <summary>
        /// Alias funcional usado en mensajes y metadata de formulario.
        /// </summary>
        public string? Alias { get; set; }

        /// <summary>
        /// Longitud maxima funcional. Valores nulos o menores que uno se ignoran.
        /// </summary>
        public int? MaxLength { get; set; }

        /// <summary>
        /// Nombres tecnicos equivalentes que deben resolver al campo canonico.
        /// </summary>
        public List<string> Equivalentes { get; set; } = [];
    }
}
