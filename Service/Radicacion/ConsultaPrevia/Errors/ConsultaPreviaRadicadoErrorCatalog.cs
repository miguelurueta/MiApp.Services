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
        public const string QueryRequestInvalido = "CONSULTA_PREVIA_QUERY_REQUEST_INVALIDO";
        public const string QueryIdPlantillaInvalido = "CONSULTA_PREVIA_QUERY_ID_PLANTILLA_INVALIDO";
        public const string QueryTipoInvalido = "CONSULTA_PREVIA_QUERY_TIPO_INVALIDO";
        public const string QueryNoConfigurada = "CONSULTA_PREVIA_QUERY_NO_CONFIGURADA";
        public const string QueryCampoNoPermitido = "CONSULTA_PREVIA_QUERY_CAMPO_NO_PERMITIDO";
        public const string QueryCampoNoVisible = "CONSULTA_PREVIA_QUERY_CAMPO_NO_VISIBLE";
        public const string QueryOperadorInvalido = "CONSULTA_PREVIA_QUERY_OPERADOR_INVALIDO";
        public const string QueryFechaInvalida = "CONSULTA_PREVIA_QUERY_FECHA_INVALIDA";
        public const string QueryPageSizeInvalido = "CONSULTA_PREVIA_QUERY_PAGE_SIZE_INVALIDO";
        public const string QuerySortInvalido = "CONSULTA_PREVIA_QUERY_SORT_INVALIDO";
        public const string QueryClaimRequired = "CONSULTA_PREVIA_QUERY_CLAIM_REQUIRED";
        public const string QueryRepositoryError = "CONSULTA_PREVIA_QUERY_REPOSITORY_ERROR";
        public const string QueryUnexpected = "CONSULTA_PREVIA_QUERY_UNEXPECTED";
        public const string DetalleRadicadoInvalido = "CONSULTA_PREVIA_DETALLE_RADICADO_INVALIDO";
        public const string DetalleIdPlantillaInvalido = "CONSULTA_PREVIA_DETALLE_ID_PLANTILLA_INVALIDO";
        public const string DetalleTipoInvalido = "CONSULTA_PREVIA_DETALLE_TIPO_INVALIDO";
        public const string DetalleNoConfigurada = "CONSULTA_PREVIA_DETALLE_NO_CONFIGURADA";
        public const string DetalleClaimRequired = "CONSULTA_PREVIA_DETALLE_CLAIM_REQUIRED";
        public const string DetalleNotFound = "CONSULTA_PREVIA_DETALLE_NOT_FOUND";
        public const string DetalleRepositoryError = "CONSULTA_PREVIA_DETALLE_REPOSITORY_ERROR";
        public const string DetalleUnexpected = "CONSULTA_PREVIA_DETALLE_UNEXPECTED";

        private static readonly IReadOnlyDictionary<string, ConsultaPreviaRadicadoErrorDescriptor> Descriptors =
            new Dictionary<string, ConsultaPreviaRadicadoErrorDescriptor>(StringComparer.OrdinalIgnoreCase)
            {
                [IdPlantillaInvalido] = Descriptor(IdPlantillaInvalido, "Validation", "validation", "IdPlantilla invalido.", "Selecciona una plantilla valida.", 400),
                [TipoInvalido] = Descriptor(TipoInvalido, "Validation", "validation", "Tipo de consulta previa invalido.", "Selecciona tipo entrante o saliente.", 400),
                [NoConfigurada] = Descriptor(NoConfigurada, "Business", "data", "La plantilla no tiene campos consultables configurados.", "La plantilla no tiene filtros configurados para consulta previa.", 400),
                [ClaimRequired] = Descriptor(ClaimRequired, "Validation", "claims", "Claim requerido ausente.", "La sesion no contiene la informacion requerida.", 400),
                [RepositoryError] = Descriptor(RepositoryError, "Technical", "repository", "Error consultando metadata de consulta previa.", "No fue posible consultar la estructura de filtros.", 500),
                [Unexpected] = Descriptor(Unexpected, "Technical", "unexpected", "Error inesperado resolviendo consulta previa.", "No fue posible resolver la estructura de filtros.", 500),
                [QueryRequestInvalido] = Descriptor(QueryRequestInvalido, "Validation", "validation", "Request de consulta previa invalido.", "Completa los datos requeridos para consultar radicados.", 400),
                [QueryIdPlantillaInvalido] = Descriptor(QueryIdPlantillaInvalido, "Validation", "validation", "IdPlantilla invalido para query.", "Selecciona una plantilla valida.", 400),
                [QueryTipoInvalido] = Descriptor(QueryTipoInvalido, "Validation", "validation", "Tipo de query invalido.", "Selecciona tipo entrante o saliente.", 400),
                [QueryNoConfigurada] = Descriptor(QueryNoConfigurada, "Business", "data", "La plantilla no tiene campos consultables para query.", "La plantilla no tiene campos configurados para consulta previa.", 400),
                [QueryCampoNoPermitido] = Descriptor(QueryCampoNoPermitido, "Validation", "filters", "Campo no permitido para consulta previa.", "El filtro solicitado no esta permitido para esta plantilla.", 400),
                [QueryCampoNoVisible] = Descriptor(QueryCampoNoVisible, "Validation", "filters", "Campo no visible para consulta previa.", "El filtro solicitado no esta visible para esta plantilla.", 400),
                [QueryOperadorInvalido] = Descriptor(QueryOperadorInvalido, "Validation", "filters", "Operador de filtro invalido.", "Usa un operador de filtro valido.", 400),
                [QueryFechaInvalida] = Descriptor(QueryFechaInvalida, "Validation", "filters", "Rango de fecha invalido.", "Verifica las fechas del filtro.", 400),
                [QueryPageSizeInvalido] = Descriptor(QueryPageSizeInvalido, "Validation", "pagination", "PageSize invalido.", "Ajusta la cantidad de registros por pagina.", 400),
                [QuerySortInvalido] = Descriptor(QuerySortInvalido, "Validation", "sorting", "Ordenamiento invalido.", "Selecciona un campo de ordenamiento permitido.", 400),
                [QueryClaimRequired] = Descriptor(QueryClaimRequired, "Validation", "claims", "Claim requerido ausente para query.", "La sesion no contiene la informacion requerida.", 400),
                [QueryRepositoryError] = Descriptor(QueryRepositoryError, "Technical", "repository", "Error consultando radicados previos.", "No fue posible consultar los radicados.", 500),
                [QueryUnexpected] = Descriptor(QueryUnexpected, "Technical", "unexpected", "Error inesperado consultando radicados previos.", "No fue posible consultar los radicados.", 500),
                [DetalleRadicadoInvalido] = Descriptor(DetalleRadicadoInvalido, "Validation", "validation", "Radicado invalido para detalle.", "Selecciona un radicado valido.", 400),
                [DetalleIdPlantillaInvalido] = Descriptor(DetalleIdPlantillaInvalido, "Validation", "validation", "IdPlantilla invalido para detalle.", "Selecciona una plantilla valida.", 400),
                [DetalleTipoInvalido] = Descriptor(DetalleTipoInvalido, "Validation", "validation", "Tipo invalido para detalle.", "Selecciona tipo entrante o saliente.", 400),
                [DetalleNoConfigurada] = Descriptor(DetalleNoConfigurada, "Business", "data", "La plantilla no tiene campos consultables para detalle.", "La plantilla no tiene campos configurados para mostrar el detalle.", 400),
                [DetalleClaimRequired] = Descriptor(DetalleClaimRequired, "Validation", "claims", "Claim requerido ausente para detalle.", "La sesion no contiene la informacion requerida.", 400),
                [DetalleNotFound] = Descriptor(DetalleNotFound, "Business", "data", "Radicado no encontrado para plantilla/tipo.", "El radicado no existe para la plantilla y tipo seleccionados.", 404),
                [DetalleRepositoryError] = Descriptor(DetalleRepositoryError, "Technical", "repository", "Error consultando detalle de radicado.", "No fue posible consultar el detalle del radicado.", 500),
                [DetalleUnexpected] = Descriptor(DetalleUnexpected, "Technical", "unexpected", "Error inesperado consultando detalle de radicado.", "No fue posible consultar el detalle del radicado.", 500)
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
