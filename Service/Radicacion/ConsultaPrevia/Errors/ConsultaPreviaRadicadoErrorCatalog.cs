namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors
{
    public static class ConsultaPreviaRadicadoErrorCatalog
    {
        public const string IdPlantillaInvalido = "CONSULTA_PREVIA_ESTRUCTURA_ID_PLANTILLA_INVALIDO";
        public const string TipoInvalido = "CONSULTA_PREVIA_ESTRUCTURA_TIPO_INVALIDO";
        public const string NoConfigurada = "CONSULTA_PREVIA_ESTRUCTURA_NO_CONFIGURADA";
        public const string ClaimRequired = "CONSULTA_PREVIA_ESTRUCTURA_CLAIM_REQUIRED";
        public const string RepositoryError = "CONSULTA_PREVIA_ESTRUCTURA_REPOSITORY_ERROR";
        public const string Unexpected = "CONSULTA_PREVIA_ESTRUCTURA_UNEXPECTED";

        private static readonly IReadOnlyDictionary<string, ConsultaPreviaRadicadoErrorDescriptor> Descriptors =
            new Dictionary<string, ConsultaPreviaRadicadoErrorDescriptor>(StringComparer.OrdinalIgnoreCase)
            {
                [IdPlantillaInvalido] = Descriptor(IdPlantillaInvalido, "Validation", "validation", "IdPlantilla invalido.", "Selecciona una plantilla valida.", 400),
                [TipoInvalido] = Descriptor(TipoInvalido, "Validation", "validation", "Tipo de consulta previa invalido.", "Selecciona tipo entrante o saliente.", 400),
                [NoConfigurada] = Descriptor(NoConfigurada, "Business", "data", "La plantilla no tiene campos consultables configurados.", "La plantilla no tiene filtros configurados para consulta previa.", 400),
                [ClaimRequired] = Descriptor(ClaimRequired, "Validation", "claims", "Claim requerido ausente.", "La sesion no contiene la informacion requerida.", 400),
                [RepositoryError] = Descriptor(RepositoryError, "Technical", "repository", "Error consultando metadata de consulta previa.", "No fue posible consultar la estructura de filtros.", 500),
                [Unexpected] = Descriptor(Unexpected, "Technical", "unexpected", "Error inesperado resolviendo consulta previa.", "No fue posible resolver la estructura de filtros.", 500)
            };

        public static IReadOnlyCollection<ConsultaPreviaRadicadoErrorDescriptor> All => Descriptors.Values.ToArray();

        public static ConsultaPreviaRadicadoErrorDescriptor Get(string? code)
        {
            return !string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code, out var descriptor)
                ? descriptor
                : Descriptors[Unexpected];
        }

        private static ConsultaPreviaRadicadoErrorDescriptor Descriptor(
            string code,
            string type,
            string phase,
            string technicalMessage,
            string userMessage,
            int httpStatus)
        {
            return new ConsultaPreviaRadicadoErrorDescriptor
            {
                Code = code,
                Type = type,
                Phase = phase,
                TechnicalMessage = technicalMessage,
                UserMessage = userMessage,
                ProbableCause = technicalMessage,
                SuggestedAction = userMessage,
                HttpStatus = httpStatus,
                MetaStatus = code
            };
        }
    }
}
