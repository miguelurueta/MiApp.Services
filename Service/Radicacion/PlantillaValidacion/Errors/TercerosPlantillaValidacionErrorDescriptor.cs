namespace MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors
{
    public sealed class TercerosPlantillaValidacionErrorDescriptor
    {
        public string Code { get; set; } = string.Empty;
        public string Type { get; set; } = "Technical";
        public string Phase { get; set; } = string.Empty;
        public string TechnicalMessage { get; set; } = string.Empty;
        public string UserMessage { get; set; } = string.Empty;
        public string ProbableCause { get; set; } = string.Empty;
        public string SuggestedAction { get; set; } = string.Empty;
        public int HttpStatus { get; set; } = 500;
        public string MetaStatus { get; set; } = string.Empty;
    }
}
