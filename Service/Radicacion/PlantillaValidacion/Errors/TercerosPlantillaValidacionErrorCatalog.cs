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
        public const string DuplicidadReglasConfigInvalida = "TERCEROS_DUPLICIDAD_REGLAS_CONFIG_INVALIDA";
        public const string DuplicidadDetectada = "TERCEROS_DUPLICIDAD_DETECTADA";
        public const string DuplicidadCandidatoRequiereRevision = "TERCEROS_DUPLICIDAD_CANDIDATO_REQUIERE_REVISION";
        public const string DuplicidadTablaInvalida = "TERCEROS_DUPLICIDAD_TABLA_INVALIDA";
        public const string DuplicidadCampoInvalido = "TERCEROS_DUPLICIDAD_CAMPO_INVALIDO";
        public const string DuplicidadEvaluacionError = "TERCEROS_DUPLICIDAD_EVALUACION_ERROR";
        public const string HomonimiaRequiereRevision = "TERCEROS_HOMONIMIA_REQUIERE_REVISION";
        public const string HomonimiaConfirmacionInvalida = "TERCEROS_HOMONIMIA_CONFIRMACION_INVALIDA";
        public const string HomonimiaConfirmada = "TERCEROS_HOMONIMIA_CONFIRMADA";
        public const string EditarValidation = "TERCEROS_EDITAR_VALIDATION";
        public const string EditarClaimRequired = "TERCEROS_EDITAR_CLAIM_REQUIRED";
        public const string EditarForbidden = "TERCEROS_EDITAR_FORBIDDEN";
        public const string EditarNotFound = "TERCEROS_EDITAR_NOT_FOUND";
        public const string EditarDuplicatedPk = "TERCEROS_EDITAR_DUPLICATED_PK";
        public const string EditarFieldNotAllowed = "TERCEROS_EDITAR_FIELD_NOT_ALLOWED";
        public const string EditarRequiredField = "TERCEROS_EDITAR_REQUIRED_FIELD";
        public const string EditarFieldTypeInvalid = "TERCEROS_EDITAR_FIELD_TYPE_INVALID";
        public const string EditarPrimaryKeyChangeForbidden = "TERCEROS_EDITAR_PRIMARY_KEY_CHANGE_FORBIDDEN";
        public const string EditarDuplicatedField = "TERCEROS_EDITAR_DUPLICATED_FIELD";
        public const string EditarRepositoryError = "TERCEROS_EDITAR_REPOSITORY_ERROR";
        public const string EditarUnexpected = "TERCEROS_EDITAR_UNEXPECTED";
        public const string EliminarValidation = "TERCEROS_ELIMINAR_VALIDATION";
        public const string EliminarClaimRequired = "TERCEROS_ELIMINAR_CLAIM_REQUIRED";
        public const string EliminarForbidden = "TERCEROS_ELIMINAR_FORBIDDEN";
        public const string EliminarNotFound = "TERCEROS_ELIMINAR_NOT_FOUND";
        public const string EliminarDuplicatedPk = "TERCEROS_ELIMINAR_DUPLICATED_PK";
        public const string EliminarHasGuiasEnvio = "TERCEROS_ELIMINAR_HAS_GUIAS_ENVIO";
        public const string EliminarHasPlantillaReferences = "TERCEROS_ELIMINAR_HAS_PLANTILLA_REFERENCES";
        public const string EliminarHasRadicacionRelation = "TERCEROS_ELIMINAR_HAS_RADICACION_RELATION";
        public const string EliminarRepositoryError = "TERCEROS_ELIMINAR_REPOSITORY_ERROR";
        public const string EliminarUnexpected = "TERCEROS_ELIMINAR_UNEXPECTED";
        public const string AutocompleteValidation = "TERCEROS_AUTOCOMPLETE_VALIDATION";
        public const string AutocompleteClaimRequired = "TERCEROS_AUTOCOMPLETE_CLAIM_REQUIRED";
        public const string AutocompleteFieldNotAllowed = "TERCEROS_AUTOCOMPLETE_FIELD_NOT_ALLOWED";
        public const string AutocompleteNotApplicable = "TERCEROS_AUTOCOMPLETE_NOT_APPLICABLE";
        public const string AutocompleteRepositoryError = "TERCEROS_AUTOCOMPLETE_REPOSITORY_ERROR";
        public const string AutocompleteUnexpected = "TERCEROS_AUTOCOMPLETE_UNEXPECTED";
        public const string PermisosClaimRequired = "TERCEROS_PERMISOS_CLAIM_REQUIRED";
        public const string PermisosForbidden = "TERCEROS_PERMISOS_FORBIDDEN";
        public const string PermisosValidation = "TERCEROS_PERMISOS_VALIDATION";
        public const string PermisosUnexpected = "TERCEROS_PERMISOS_UNEXPECTED";
        public const string UbicacionValidation = "TERCEROS_UBICACION_VALIDATION";
        public const string UbicacionClaimRequired = "TERCEROS_UBICACION_CLAIM_REQUIRED";
        public const string UbicacionDisabled = "TERCEROS_UBICACION_DISABLED";
        public const string UbicacionCampoNoConfigurado = "TERCEROS_UBICACION_CAMPO_NO_CONFIGURADO";
        public const string UbicacionRepositoryError = "TERCEROS_UBICACION_REPOSITORY_ERROR";
        public const string UbicacionUnexpected = "TERCEROS_UBICACION_UNEXPECTED";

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
                [CrearUnexpected] = Descriptor(CrearUnexpected, "Technical", "unexpected", "Error inesperado creando tercero.", "No fue posible crear el tercero.", 500),
                [DuplicidadReglasConfigInvalida] = Descriptor(DuplicidadReglasConfigInvalida, "Configuration", "duplicidad", "Configuracion invalida en reglas de duplicidad de tercero.", "La configuracion de duplicidad del formulario requiere revision.", 500),
                [DuplicidadDetectada] = Descriptor(DuplicidadDetectada, "Business", "duplicidad", "Duplicidad detectada por reglas configurables de tercero.", "Ya existe un tercero con datos equivalentes.", 409),
                [DuplicidadCandidatoRequiereRevision] = Descriptor(DuplicidadCandidatoRequiereRevision, "Business", "duplicidad", "Candidato de duplicidad requiere revision.", "Existe un tercero similar que debe revisarse antes de continuar.", 409),
                [DuplicidadTablaInvalida] = Descriptor(DuplicidadTablaInvalida, "Configuration", "duplicidad", "Tabla dinamica invalida para evaluar duplicidad.", "La configuracion tecnica del formulario requiere revision.", 500),
                [DuplicidadCampoInvalido] = Descriptor(DuplicidadCampoInvalido, "Configuration", "duplicidad", "Campo dinamico invalido para evaluar duplicidad.", "La configuracion tecnica de campos requiere revision.", 500),
                [DuplicidadEvaluacionError] = Descriptor(DuplicidadEvaluacionError, "Technical", "duplicidad", "Error evaluando reglas de duplicidad de tercero.", "No fue posible validar duplicidad del tercero.", 500),
                [HomonimiaRequiereRevision] = Descriptor(HomonimiaRequiereRevision, "Business", "homonimia", "Homonimia empresarial requiere revision.", "Existe un tercero con nombre empresarial equivalente. Revise los candidatos antes de continuar.", 409),
                [HomonimiaConfirmacionInvalida] = Descriptor(HomonimiaConfirmacionInvalida, "Validation", "homonimia", "Confirmacion de homonimia invalida.", "La confirmacion de homonimia no corresponde a los candidatos encontrados.", 400),
                [HomonimiaConfirmada] = Descriptor(HomonimiaConfirmada, "Business", "homonimia", "Homonimia empresarial confirmada por el usuario.", "La homonimia fue revisada y confirmada.", 200),
                [EditarValidation] = Descriptor(EditarValidation, "Validation", "validation", "Solicitud invalida para editar tercero.", "Revisa los datos enviados para editar el tercero.", 400),
                [EditarClaimRequired] = Descriptor(EditarClaimRequired, "Validation", "claims", "Claim defaulalias requerido para editar tercero.", "La sesion no tiene la base de datos asociada.", 400),
                [EditarForbidden] = Descriptor(EditarForbidden, "Business", "permissions", "Permiso insuficiente para editar tercero.", "No tienes permisos para editar terceros.", 400),
                [EditarNotFound] = Descriptor(EditarNotFound, "Business", "data", "No se encontro el tercero a editar.", "El tercero seleccionado ya no existe o no pertenece a la plantilla.", 400),
                [EditarDuplicatedPk] = Descriptor(EditarDuplicatedPk, "Business", "data", "La busqueda por primary key retorno mas de un registro para editar.", "Existe una inconsistencia en los datos del tercero.", 400),
                [EditarFieldNotAllowed] = Descriptor(EditarFieldNotAllowed, "Validation", "fields", "Campo no permitido para editar la plantilla de validacion.", "El formulario contiene campos que no pertenecen a la plantilla.", 400),
                [EditarRequiredField] = Descriptor(EditarRequiredField, "Validation", "fields", "Campo obligatorio ausente para editar tercero.", "Completa los campos obligatorios del tercero.", 400),
                [EditarFieldTypeInvalid] = Descriptor(EditarFieldTypeInvalid, "Validation", "fields", "Campo no cumple tipo o longitud configurada para editar.", "Revisa el tipo o longitud de los campos enviados.", 400),
                [EditarPrimaryKeyChangeForbidden] = Descriptor(EditarPrimaryKeyChangeForbidden, "Validation", "fields", "No se permite modificar la primary key del tercero.", "No modifiques el identificador tecnico del tercero.", 400),
                [EditarDuplicatedField] = Descriptor(EditarDuplicatedField, "Business", "fields", "Campo unico duplicado para editar tercero.", "Ya existe otro tercero con uno de los datos enviados.", 400),
                [EditarRepositoryError] = Descriptor(EditarRepositoryError, "Technical", "repository", "Error controlado editando tercero.", "No fue posible editar el tercero.", 500),
                [EditarUnexpected] = Descriptor(EditarUnexpected, "Technical", "unexpected", "Error inesperado editando tercero.", "No fue posible editar el tercero.", 500),
                [EliminarValidation] = Descriptor(EliminarValidation, "Validation", "validation", "Solicitud invalida para eliminar tercero.", "Revisa los datos enviados para eliminar el tercero.", 400),
                [EliminarClaimRequired] = Descriptor(EliminarClaimRequired, "Validation", "claims", "Claim defaulalias requerido para eliminar tercero.", "La sesion no tiene la base de datos asociada.", 400),
                [EliminarForbidden] = Descriptor(EliminarForbidden, "Business", "permissions", "Permiso insuficiente para eliminar tercero.", "No tienes permisos para eliminar terceros.", 400),
                [EliminarNotFound] = Descriptor(EliminarNotFound, "Business", "data", "No se encontro el tercero a eliminar.", "El tercero seleccionado ya no existe o no pertenece a la plantilla.", 400),
                [EliminarDuplicatedPk] = Descriptor(EliminarDuplicatedPk, "Business", "data", "La busqueda por primary key retorno mas de un registro para eliminar.", "Existe una inconsistencia en los datos del tercero.", 400),
                [EliminarHasGuiasEnvio] = Descriptor(EliminarHasGuiasEnvio, "Business", "integrity", "El tercero tiene guias de envio registradas.", "El tercero tiene guias de envio registradas y no se puede eliminar.", 400),
                [EliminarHasPlantillaReferences] = Descriptor(EliminarHasPlantillaReferences, "Business", "integrity", "El tercero esta referenciado por plantillas de radicacion.", "El tercero tiene registros relacionados en plantillas de radicacion y no se puede eliminar.", 400),
                [EliminarHasRadicacionRelation] = Descriptor(EliminarHasRadicacionRelation, "Business", "integrity", "El tercero esta relacionado con radicados.", "El tercero esta relacionado con radicados y no se puede eliminar.", 400),
                [EliminarRepositoryError] = Descriptor(EliminarRepositoryError, "Technical", "repository", "Error controlado eliminando tercero.", "No fue posible eliminar el tercero.", 500),
                [EliminarUnexpected] = Descriptor(EliminarUnexpected, "Technical", "unexpected", "Error inesperado eliminando tercero.", "No fue posible eliminar el tercero.", 500),
                [AutocompleteValidation] = Descriptor(AutocompleteValidation, "Validation", "validation", "Solicitud invalida para autocomplete de tercero.", "Revisa los datos enviados para consultar opciones del campo.", 400),
                [AutocompleteClaimRequired] = Descriptor(AutocompleteClaimRequired, "Validation", "claims", "Claim defaulalias requerido para autocomplete de tercero.", "La sesion no tiene la base de datos asociada.", 400),
                [AutocompleteFieldNotAllowed] = Descriptor(AutocompleteFieldNotAllowed, "Validation", "fields", "Campo no permitido para autocomplete de tercero.", "El campo no pertenece a la plantilla o no esta habilitado para autocomplete.", 400),
                [AutocompleteNotApplicable] = Descriptor(AutocompleteNotApplicable, "Business", "fields", "El campo no aplica para autocomplete de tercero.", "El campo no tiene fuente de opciones configurada.", 400),
                [AutocompleteRepositoryError] = Descriptor(AutocompleteRepositoryError, "Technical", "repository", "Error controlado consultando autocomplete de tercero.", "No fue posible consultar las opciones del campo.", 500),
                [AutocompleteUnexpected] = Descriptor(AutocompleteUnexpected, "Technical", "unexpected", "Error inesperado consultando autocomplete de tercero.", "No fue posible consultar las opciones del campo.", 500),
                [PermisosClaimRequired] = Descriptor(PermisosClaimRequired, "Validation", "claims", "Claim de permisos requerido para terceros.", "La sesion no tiene permisos cargados para terceros.", 400),
                [PermisosForbidden] = Descriptor(PermisosForbidden, "Business", "permissions", "Permiso JWT insuficiente para terceros.", "No tienes permisos para ejecutar esta accion sobre terceros.", 400),
                [PermisosValidation] = Descriptor(PermisosValidation, "Validation", "permissions", "Solicitud invalida para validar permisos de tercero.", "Revisa la accion solicitada sobre terceros.", 400),
                [PermisosUnexpected] = Descriptor(PermisosUnexpected, "Technical", "unexpected", "Error inesperado validando permisos de tercero.", "No fue posible validar los permisos sobre terceros.", 500),
                [UbicacionValidation] = Descriptor(UbicacionValidation, "Validation", "ubicacion", "Solicitud invalida para ubicacion de tercero.", "Revisa los datos enviados para consultar ubicacion.", 400),
                [UbicacionClaimRequired] = Descriptor(UbicacionClaimRequired, "Validation", "claims", "Claim defaulalias requerido para ubicacion de tercero.", "La sesion no tiene la base de datos asociada.", 400),
                [UbicacionDisabled] = Descriptor(UbicacionDisabled, "Business", "ubicacion", "Ubicacion no habilitada para el script de tercero.", "La plantilla no tiene habilitada la seleccion de ubicacion.", 400),
                [UbicacionCampoNoConfigurado] = Descriptor(UbicacionCampoNoConfigurado, "Business", "configuration", "Ubicacion habilitada sin campos Pais/Departamento/Municipio visibles.", "La plantilla no tiene configurados los campos de ubicacion.", 400),
                [UbicacionRepositoryError] = Descriptor(UbicacionRepositoryError, "Technical", "repository", "Error controlado consultando ubicacion de tercero.", "No fue posible consultar la ubicacion del tercero.", 500),
                [UbicacionUnexpected] = Descriptor(UbicacionUnexpected, "Technical", "unexpected", "Error inesperado consultando ubicacion de tercero.", "No fue posible consultar la ubicacion del tercero.", 500)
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
