namespace MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors
{
    public static class TercerosPlantillaValidacionErrorCatalog
    {
        public const string Validation = "TERCEROS_FORMULARIO_VALIDATION";
        public const string ClaimRequired = "TERCEROS_FORMULARIO_CLAIM_REQUIRED";
        public const string Forbidden = "TERCEROS_FORMULARIO_FORBIDDEN";
        public const string NotFound = "TERCEROS_FORMULARIO_NOT_FOUND";
        public const string DuplicatedPk = "TERCEROS_FORMULARIO_DUPLICATED_PK";
        public const string RepositoryError = "TERCEROS_FORMULARIO_REPOSITORY_ERROR";
        public const string Unexpected = "TERCEROS_FORMULARIO_UNEXPECTED";

        private static readonly IReadOnlyDictionary<string, TercerosPlantillaValidacionErrorDescriptor> Descriptors =
            new Dictionary<string, TercerosPlantillaValidacionErrorDescriptor>(StringComparer.OrdinalIgnoreCase)
            {
                [Validation] = Descriptor(Validation, "Validation", "validation", "Solicitud invalida para formulario de tercero.", "Revisa los datos enviados para cargar el formulario.", 400),
                [ClaimRequired] = Descriptor(ClaimRequired, "Validation", "claims", "Claim defaulalias requerido.", "La sesion no tiene la base de datos asociada.", 400),
                [Forbidden] = Descriptor(Forbidden, "Business", "permissions", "Permiso insuficiente para el modo solicitado.", "No tienes permisos para ejecutar esta accion sobre terceros.", 400),
                [NotFound] = Descriptor(NotFound, "Business", "data", "No se encontraron datos para el formulario de tercero.", "No fue posible encontrar la configuracion o el registro solicitado.", 400),
                [DuplicatedPk] = Descriptor(DuplicatedPk, "Business", "data", "La busqueda por primary key retorno mas de un registro.", "Existe una inconsistencia en los datos del tercero.", 400),
                [RepositoryError] = Descriptor(RepositoryError, "Technical", "repository", "Error controlado consultando datos de tercero.", "No fue posible consultar la informacion del tercero.", 500),
                [Unexpected] = Descriptor(Unexpected, "Technical", "unexpected", "Error inesperado cargando formulario de tercero.", "No fue posible cargar el formulario de tercero.", 500)
            };

        public static TercerosPlantillaValidacionErrorDescriptor Resolve(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code, out var descriptor))
            {
                return descriptor;
            }

            return Descriptors[Unexpected];
        }

        private static TercerosPlantillaValidacionErrorDescriptor Descriptor(
            string code,
            string type,
            string phase,
            string technicalMessage,
            string userMessage,
            int httpStatus)
        {
            return new TercerosPlantillaValidacionErrorDescriptor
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
