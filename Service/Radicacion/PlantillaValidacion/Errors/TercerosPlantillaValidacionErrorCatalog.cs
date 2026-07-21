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
        public const string CrearValidation = "TERCEROS_CREAR_VALIDATION";
        public const string CrearClaimRequired = "TERCEROS_CREAR_CLAIM_REQUIRED";
        public const string CrearForbidden = "TERCEROS_CREAR_FORBIDDEN";
        public const string CrearFieldNotAllowed = "TERCEROS_CREAR_FIELD_NOT_ALLOWED";
        public const string CrearRequiredField = "TERCEROS_CREAR_REQUIRED_FIELD";
        public const string CrearFieldTypeInvalid = "TERCEROS_CREAR_FIELD_TYPE_INVALID";
        public const string CrearDuplicatedField = "TERCEROS_CREAR_DUPLICATED_FIELD";
        public const string CrearRepositoryError = "TERCEROS_CREAR_REPOSITORY_ERROR";
        public const string CrearUnexpected = "TERCEROS_CREAR_UNEXPECTED";

        private static readonly IReadOnlyDictionary<string, TercerosPlantillaValidacionErrorDescriptor> Descriptors =
            new Dictionary<string, TercerosPlantillaValidacionErrorDescriptor>(StringComparer.OrdinalIgnoreCase)
            {
                [Validation] = Descriptor(Validation, "Validation", "validation", "Solicitud invalida para formulario de tercero.", "Revisa los datos enviados para cargar el formulario.", 400),
                [ClaimRequired] = Descriptor(ClaimRequired, "Validation", "claims", "Claim defaulalias requerido.", "La sesion no tiene la base de datos asociada.", 400),
                [Forbidden] = Descriptor(Forbidden, "Business", "permissions", "Permiso insuficiente para el modo solicitado.", "No tienes permisos para ejecutar esta accion sobre terceros.", 400),
                [NotFound] = Descriptor(NotFound, "Business", "data", "No se encontraron datos para el formulario de tercero.", "No fue posible encontrar la configuracion o el registro solicitado.", 400),
                [DuplicatedPk] = Descriptor(DuplicatedPk, "Business", "data", "La busqueda por primary key retorno mas de un registro.", "Existe una inconsistencia en los datos del tercero.", 400),
                [RepositoryError] = Descriptor(RepositoryError, "Technical", "repository", "Error controlado consultando datos de tercero.", "No fue posible consultar la informacion del tercero.", 500),
                [Unexpected] = Descriptor(Unexpected, "Technical", "unexpected", "Error inesperado cargando formulario de tercero.", "No fue posible cargar el formulario de tercero.", 500),
                [CrearValidation] = Descriptor(CrearValidation, "Validation", "validation", "Solicitud invalida para crear tercero.", "Revisa los datos enviados para crear el tercero.", 400),
                [CrearClaimRequired] = Descriptor(CrearClaimRequired, "Validation", "claims", "Claim defaulalias requerido para crear tercero.", "La sesion no tiene la base de datos asociada.", 400),
                [CrearForbidden] = Descriptor(CrearForbidden, "Business", "permissions", "Permiso insuficiente para crear tercero.", "No tienes permisos para crear terceros.", 400),
                [CrearFieldNotAllowed] = Descriptor(CrearFieldNotAllowed, "Validation", "fields", "Campo no permitido para la plantilla de validacion.", "El formulario contiene campos que no pertenecen a la plantilla.", 400),
                [CrearRequiredField] = Descriptor(CrearRequiredField, "Validation", "fields", "Campo obligatorio ausente para crear tercero.", "Completa los campos obligatorios del tercero.", 400),
                [CrearFieldTypeInvalid] = Descriptor(CrearFieldTypeInvalid, "Validation", "fields", "Campo no cumple tipo o longitud configurada.", "Revisa el tipo o longitud de los campos enviados.", 400),
                [CrearDuplicatedField] = Descriptor(CrearDuplicatedField, "Business", "fields", "Campo unico duplicado para crear tercero.", "Ya existe un tercero con uno de los datos enviados.", 400),
                [CrearRepositoryError] = Descriptor(CrearRepositoryError, "Technical", "repository", "Error controlado creando tercero.", "No fue posible crear el tercero.", 500),
                [CrearUnexpected] = Descriptor(CrearUnexpected, "Technical", "unexpected", "Error inesperado creando tercero.", "No fue posible crear el tercero.", 500)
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
