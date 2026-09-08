using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors
{
    public sealed class ConsultaPreviaRadicadoErrorResponseFactory
    {
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex SqlRegex = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SqlNearRegex = new(@"\bnear\s+'[^']*'", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex MysqlSyntaxRegex = new(@"You have an error in your SQL syntax;[^|]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);

        public AppResponses<T> Validation<T>(string code, string field, string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(code), field, requestId, detail);
        }

        public AppResponses<T> Repository<T>(string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.RepositoryError), null, requestId, detail);
        }

        public AppResponses<T> Unexpected<T>(string? requestId, string? detail = null)
        {
            return FromDescriptor<T>(ConsultaPreviaRadicadoErrorCatalog.Get(ConsultaPreviaRadicadoErrorCatalog.Unexpected), null, requestId, detail);
        }

        public AppResponses<T> FromDescriptor<T>(
            ConsultaPreviaRadicadoErrorDescriptor descriptor,
            string? field,
            string? requestId,
            string? detail = null)
        {
            var effectiveRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
            var sanitizedDetail = Sanitize(detail);
            var message = string.IsNullOrWhiteSpace(sanitizedDetail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {sanitizedDetail}";

            return new AppResponses<T>
            {
                success = false,
                message = $"{message} | code={descriptor.Code} | requestId={effectiveRequestId}",
                data = default!,
                errors =
                [
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Field = string.IsNullOrWhiteSpace(field) ? descriptor.Phase : field,
                        Message = descriptor.UserMessage,
                        UserMessage = descriptor.UserMessage
                    }
                ],
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = effectiveRequestId,
                    ResponseVersion = "1.0"
                }
            };
        }

        public static int ResolveHttpStatus(string? code)
        {
            return ConsultaPreviaRadicadoErrorCatalog.Get(code).HttpStatus;
        }

        public static string Sanitize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var value = raw.Trim();
            value = WindowsPathRegex.Replace(value, "[path]");
            value = SqlRegex.Replace(value, "[sql]");
            value = MysqlSyntaxRegex.Replace(value, "[sql]");
            value = SqlNearRegex.Replace(value, "near [sql]");
            value = SecretRegex.Replace(value, "$1=[secret]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");

            return value.Length <= 300 ? value : value[..300];
        }
    }
}
