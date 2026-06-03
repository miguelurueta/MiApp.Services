namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors
{
    public sealed class StorageAnexoRespuestaErrorDescriptor
    {
        public string Code { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public string TechnicalMessage { get; init; } = string.Empty;
        public string UserMessage { get; init; } = string.Empty;
        public int HttpStatus { get; init; }
        public string MetaStatus { get; init; } = string.Empty;
        public string SuggestedAction { get; init; } = string.Empty;
    }
}
