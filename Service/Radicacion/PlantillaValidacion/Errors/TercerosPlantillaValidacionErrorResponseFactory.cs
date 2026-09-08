using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors
{
    public static class TercerosPlantillaValidacionErrorResponseFactory
    {
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UncPathRegex = new(@"\\\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UnixPathRegex = new(@"(?<=\s|^)/(var|mnt|tmp|home|etc|usr)/[^\s""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);
        private static readonly Regex SqlRegex = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static AppResponses<T> Build<T>(
            string code,
            string? requestId,
            string? field = null,
            string? technicalDetail = null,
            IReadOnlyDictionary<string, object?>? metadata = null)
        {
            var descriptor = TercerosPlantillaValidacionErrorCatalog.Resolve(code);
            var effectiveRequestId = EnsureRequestId(requestId);

            return new AppResponses<T>
            {
                success = false,
                message = BuildTechnicalMessage(descriptor, effectiveRequestId, technicalDetail),
                data = default!,
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = effectiveRequestId,
                    Metadata = metadata == null
                        ? null
                        : new Dictionary<string, object?>(metadata, StringComparer.OrdinalIgnoreCase)
                },
                errors = new object[]
                {
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Field = string.IsNullOrWhiteSpace(field) ? descriptor.Phase : field,
                        Message = descriptor.UserMessage,
                        UserMessage = descriptor.UserMessage
                    }
                }
            };
        }

        public static string EnsureRequestId(string? requestId)
        {
            return string.IsNullOrWhiteSpace(requestId)
                ? Guid.NewGuid().ToString("N")
                : requestId.Trim();
        }

        public static int ResolveHttpStatus(string? code)
        {
            return TercerosPlantillaValidacionErrorCatalog.Resolve(code).HttpStatus;
        }

        public static string Sanitize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var value = raw.Trim();
            value = WindowsPathRegex.Replace(value, "[path]");
            value = UncPathRegex.Replace(value, "[path]");
            value = UnixPathRegex.Replace(value, "[path]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");
            value = SqlRegex.Replace(value, "[sql]");
            value = SecretRegex.Replace(value, "$1=[secret]");

            return value.Length <= 300 ? value : value.Substring(0, 300);
        }

        private static string BuildTechnicalMessage(
            TercerosPlantillaValidacionErrorDescriptor descriptor,
            string requestId,
            string? technicalDetail)
        {
            var detail = Sanitize(technicalDetail);
            var message = string.IsNullOrWhiteSpace(detail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {detail}";

            return $"{message} | code={descriptor.Code} | requestId={requestId}";
        }
    }
}
