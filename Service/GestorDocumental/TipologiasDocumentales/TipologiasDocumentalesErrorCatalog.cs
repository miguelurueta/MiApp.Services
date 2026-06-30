using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales
{
    public static class TipologiasDocumentalesErrorCatalog
    {
        public const string AliasRequired = "TIPDOC-AUTH-ALIAS-REQUIRED";
        public const string ContextRequired = "TIPDOC-VAL-CONTEXT-REQUIRED";
        public const string ContextInvalid = "TIPDOC-VAL-CONTEXT-INVALID";
        public const string ParameterRequired = "TIPDOC-VAL-PARAM-REQUIRED";
        public const string ContextNotResolved = "TIPDOC-CTX-NOT-RESOLVED";
        public const string WorkflowRouteNotResolved = "TIPDOC-WF-ROUTE-NOT-RESOLVED";
        public const string WorkflowRouteMismatch = "TIPDOC-WF-ROUTE-MISMATCH";
        public const string RepositoryFailed = "TIPDOC-DB-QUERY-FAILED";
        public const string UnexpectedError = "TIPDOC-UNEXPECTED-ERROR";

        private static readonly IReadOnlyDictionary<string, TipologiasDocumentalesErrorDescriptor> Descriptors =
            new[]
            {
                D(AliasRequired, "Security", "defaulalias", "DefaultDbAlias requerido", "No fue posible identificar la base de datos de trabajo", 400, "error"),
                D(ContextRequired, "Validation", "contexto", "Contexto requerido", "Debe indicar un contexto valido para consultar tipologias documentales", 400, "error"),
                D(ContextInvalid, "Validation", "contexto", "Contexto invalido", "El contexto indicado no esta soportado", 400, "error"),
                D(ParameterRequired, "Validation", "parametros", "Parametro requerido", "Debe completar los parametros requeridos por el contexto", 400, "error"),
                D(ContextNotResolved, "Validation", "contexto", "Contexto documental no resuelto", "No fue posible resolver el contexto documental para consultar tipologias", 400, "error"),
                D(WorkflowRouteNotResolved, "Validation", "idTareaWf", "Ruta workflow no resuelta", "No fue posible resolver la ruta workflow desde la tarea", 400, "error"),
                D(WorkflowRouteMismatch, "Validation", "idRutaWf", "Ruta workflow inconsistente", "La ruta workflow enviada no corresponde a la tarea workflow", 400, "error"),
                D(RepositoryFailed, "Infrastructure", "repository", "Consulta de tipologias fallida", "No fue posible consultar las tipologias documentales", 500, "error"),
                D(UnexpectedError, "Error", "tipologiasDocumentales", "Error inesperado en tipologias documentales", "Ocurrio un error inesperado al consultar tipologias documentales", 500, "error")
            }.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

        public static TipologiasDocumentalesErrorDescriptor Resolve(string? code)
        {
            return !string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code.Trim(), out var descriptor)
                ? descriptor
                : Descriptors[UnexpectedError];
        }

        private static TipologiasDocumentalesErrorDescriptor D(
            string code,
            string type,
            string field,
            string technicalMessage,
            string userMessage,
            int httpStatus,
            string metaStatus)
        {
            return new TipologiasDocumentalesErrorDescriptor
            {
                Code = code,
                Type = type,
                Field = field,
                TechnicalMessage = technicalMessage,
                UserMessage = userMessage,
                HttpStatus = httpStatus,
                MetaStatus = metaStatus
            };
        }
    }

    public sealed class TipologiasDocumentalesErrorDescriptor
    {
        public string Code { get; init; } = string.Empty;
        public string Type { get; init; } = string.Empty;
        public string Field { get; init; } = string.Empty;
        public string TechnicalMessage { get; init; } = string.Empty;
        public string UserMessage { get; init; } = string.Empty;
        public int HttpStatus { get; init; }
        public string MetaStatus { get; init; } = string.Empty;
    }

    public static class TipologiasDocumentalesErrorResponseFactory
    {
        private static readonly Regex SqlRegex = new(@"\b(SELECT|INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|TRUNCATE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);

        public static AppResponses<T> Build<T>(
            string code,
            string? requestId,
            string? field = null,
            string? technicalDetail = null,
            T? data = default)
        {
            var descriptor = TipologiasDocumentalesErrorCatalog.Resolve(code);
            var effectiveRequestId = EnsureRequestId(requestId);
            var detail = Sanitize(technicalDetail);
            var message = string.IsNullOrWhiteSpace(detail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {detail}";

            return new AppResponses<T>
            {
                success = false,
                message = $"{message} | code={descriptor.Code} | requestId={effectiveRequestId}",
                data = data!,
                meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = effectiveRequestId, Total = 0 },
                errors =
                [
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Field = string.IsNullOrWhiteSpace(field) ? descriptor.Field : field,
                        Message = descriptor.UserMessage,
                        UserMessage = descriptor.UserMessage
                    }
                ]
            };
        }

        public static int ResolveHttpStatus(string code)
        {
            return TipologiasDocumentalesErrorCatalog.Resolve(code).HttpStatus;
        }

        public static string EnsureRequestId(string? requestId)
        {
            return string.IsNullOrWhiteSpace(requestId)
                ? Guid.NewGuid().ToString("N")
                : requestId.Trim();
        }

        public static string Sanitize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var value = raw.Trim();
            value = WindowsPathRegex.Replace(value, "[path]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");
            value = SqlRegex.Replace(value, "[sql]");
            value = SecretRegex.Replace(value, "$1=[secret]");
            return value.Length <= 300 ? value : value[..300];
        }
    }
}
