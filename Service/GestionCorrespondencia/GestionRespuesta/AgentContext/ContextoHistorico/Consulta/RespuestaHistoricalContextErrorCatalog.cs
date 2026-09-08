namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.Consulta
{
    public static class RespuestaHistoricalContextErrorCatalog
    {
        public const string InvalidRequest = "CTX_HIST_INVALID_REQUEST";
        public const string MissingDefaultAlias = "CTX_HIST_DEFAULT_ALIAS_REQUIRED";
        public const string InvalidUsuario = "CTX_HIST_INVALID_USER";
        public const string MissingFilters = "CTX_HIST_FILTER_REQUIRED";
        public const string InvalidLimit = "CTX_HIST_INVALID_LIMIT";
        public const string RepositoryFailed = "CTX_HIST_REPOSITORY_FAILED";
        public const string Unexpected = "CTX_HIST_UNEXPECTED";

        public static RespuestaHistoricalContextErrorDescriptor Resolve(string code)
        {
            return code switch
            {
                InvalidRequest => new(code, "Validation", "Request invalido", "Revise los datos enviados.", 400, "invalid"),
                MissingDefaultAlias => new(code, "Validation", "DefaultDbAlias requerido", "No fue posible identificar la empresa de trabajo.", 400, "invalid"),
                InvalidUsuario => new(code, "Validation", "Usuario invalido", "No fue posible validar la sesion para consultar contexto historico.", 400, "invalid"),
                MissingFilters => new(code, "Validation", "Debe enviar al menos un filtro", "Ingrese radicado, tarea, respuesta o tramite.", 400, "invalid"),
                InvalidLimit => new(code, "Validation", "Limite invalido", "Revise los limites de respuestas y documentos.", 400, "invalid"),
                RepositoryFailed => new(code, "Repository", "Error consultando read model", "No fue posible consultar el contexto historico.", 500, "error"),
                _ => new(Unexpected, "Exception", "Error inesperado", "No fue posible consultar el contexto historico.", 500, "error")
            };
        }
    }

    public sealed record RespuestaHistoricalContextErrorDescriptor(
        string Code,
        string Type,
        string TechnicalMessage,
        string UserMessage,
        int HttpStatus,
        string MetaStatus);
}
