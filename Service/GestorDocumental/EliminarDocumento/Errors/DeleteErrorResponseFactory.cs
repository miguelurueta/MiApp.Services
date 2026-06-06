using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Errors
{
    public static class DeleteErrorResponseFactory
    {
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UncPathRegex = new(@"\\\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UnixPathRegex = new(@"(?<=\s|^)/(var|mnt|tmp|home|etc|usr|opt)/[^\s""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);
        private static readonly Regex SqlRegex = new(@"\b(SELECT\s+[\s\S]*?\s+FROM|INSERT\s+INTO|UPDATE\s+\S+\s+SET|DELETE\s+FROM|MERGE\s+INTO|DROP\s+TABLE|ALTER\s+TABLE|CREATE\s+TABLE|TRUNCATE\s+TABLE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|secret|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex BearerRegex = new(@"\bBearer\s+[A-Za-z0-9\-\._~\+\/]+=*", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static AppResponses<T?> Build<T>(
            string code,
            string? requestId,
            string? field = null,
            string? technicalDetail = null,
            object? data = null)
        {
            var descriptor = DeleteErrorCatalog.Resolve(code);
            if (!IsDescriptorValid(descriptor))
            {
                descriptor = DeleteErrorCatalog.Resolve(DeleteErrorCatalog.Unexpected);
                technicalDetail = "Delete error descriptor validation failed";
            }

            var effectiveRequestId = EnsureRequestId(requestId);
            var response = BuildCore<T>(
                descriptor,
                effectiveRequestId,
                new object[] { ToAppError(descriptor, field, technicalDetail) },
                technicalDetail,
                data);

            return IsResponseValid(response)
                ? response
                : BuildUnexpected<T>(effectiveRequestId, "Delete error response validation failed");
        }

        public static AppResponses<T?> BuildFromRestriction<T>(
            StorageDeleteRestrictionResult? restrictionResult,
            string? requestId,
            string? technicalDetail = null)
        {
            var effectiveRequestId = EnsureRequestId(requestId);
            var errors = restrictionResult?.Errors?.Where(e => e != null).ToArray()
                ?? Array.Empty<StorageDeleteRestrictionError>();

            if (errors.Length == 0)
            {
                return Build<T>(
                    DeleteErrorCatalog.RuntimeInvalid,
                    effectiveRequestId,
                    "delete",
                    technicalDetail ?? "Delete restriction blocked without errors");
            }

            var firstDescriptor = DeleteErrorCatalog.Resolve(errors[0].Code);
            if (!IsDescriptorValid(firstDescriptor))
            {
                return BuildUnexpected<T>(effectiveRequestId, "Delete restriction descriptor validation failed");
            }

            var appErrors = errors
                .Select(error =>
                {
                    var descriptor = DeleteErrorCatalog.Resolve(error.Code);
                    return (object)ToAppError(descriptor, error.Field, error.Message);
                })
                .ToArray();

            var detail = technicalDetail ?? errors[0].Message;
            var response = BuildCore<T>(firstDescriptor, effectiveRequestId, appErrors, detail, data: null);

            return IsResponseValid(response)
                ? response
                : BuildUnexpected<T>(effectiveRequestId, "Delete restriction response validation failed");
        }

        public static AppResponses<T?> BuildFromTransaction<T>(
            StorageDeleteTransactionResult? transactionResult,
            string? requestId)
        {
            var effectiveRequestId = EnsureRequestId(requestId);
            if (transactionResult == null)
            {
                return Build<T>(
                    DeleteErrorCatalog.DbMutationFailed,
                    effectiveRequestId,
                    "transaction",
                    "Delete transaction result is null");
            }

            return Build<T>(
                transactionResult.Code,
                effectiveRequestId,
                "delete",
                transactionResult.Message);
        }

        public static int ResolveHttpStatus(string? code)
        {
            return DeleteErrorCatalog.ResolveHttpStatus(code);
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

            var value = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
            value = WindowsPathRegex.Replace(value, "[REDACTED_PATH]");
            value = UncPathRegex.Replace(value, "[REDACTED_PATH]");
            value = UnixPathRegex.Replace(value, "[REDACTED_PATH]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");
            value = SqlRegex.Replace(value, "[sql]");
            value = BearerRegex.Replace(value, "Bearer [secret]");
            value = SecretRegex.Replace(value, "$1=[secret]");

            return value.Length <= 500 ? value : value.Substring(0, 500);
        }

        private static AppResponses<T?> BuildCore<T>(
            DeleteErrorDescriptor descriptor,
            string requestId,
            object[] appErrors,
            string? technicalDetail,
            object? data)
        {
            var technical = BuildTechnicalMessage(descriptor, requestId, technicalDetail);
            return new AppResponses<T?>
            {
                success = false,
                message = technical,
                data = data is T typed ? typed : default,
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = requestId
                },
                errors = appErrors.Length == 0
                    ? new object[] { ToAppError(descriptor, null) }
                    : appErrors
            };
        }

        private static AppResponses<T?> BuildUnexpected<T>(string requestId, string technicalDetail)
        {
            var descriptor = DeleteErrorCatalog.Resolve(DeleteErrorCatalog.Unexpected);
            return BuildCore<T>(
                descriptor,
                requestId,
                new object[] { ToAppError(descriptor, "delete") },
                technicalDetail,
                data: null);
        }

        private static AppError ToAppError(
            DeleteErrorDescriptor descriptor,
            string? field,
            string? sourceMessage = null)
        {
            var message = Sanitize(sourceMessage);
            if (string.IsNullOrWhiteSpace(message))
            {
                message = !string.IsNullOrWhiteSpace(descriptor.TechnicalMessage)
                    ? descriptor.TechnicalMessage
                    : descriptor.UserMessage;
            }

            return new AppError
            {
                Type = descriptor.Type,
                Code = descriptor.Code,
                Field = string.IsNullOrWhiteSpace(field) ? descriptor.Phase : field,
                Message = message,
                UserMessage = descriptor.UserMessage
            };
        }

        private static string BuildTechnicalMessage(
            DeleteErrorDescriptor descriptor,
            string requestId,
            string? technicalDetail)
        {
            var detail = Sanitize(technicalDetail);
            var message = string.IsNullOrWhiteSpace(detail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {detail}";

            return $"{message} | code={descriptor.Code} | requestId={requestId}";
        }

        private static bool IsDescriptorValid(DeleteErrorDescriptor? descriptor)
        {
            return descriptor != null
                && !string.IsNullOrWhiteSpace(descriptor.Code)
                && !string.IsNullOrWhiteSpace(descriptor.Type)
                && !string.IsNullOrWhiteSpace(descriptor.Phase)
                && !string.IsNullOrWhiteSpace(descriptor.TechnicalMessage)
                && !string.IsNullOrWhiteSpace(descriptor.UserMessage)
                && !string.IsNullOrWhiteSpace(descriptor.MetaStatus)
                && descriptor.HttpStatus >= 400
                && descriptor.HttpStatus <= 599;
        }

        private static bool IsResponseValid<T>(AppResponses<T?> response)
        {
            if (response == null
                || response.success
                || response.meta == null
                || string.IsNullOrWhiteSpace(response.meta.Status)
                || string.IsNullOrWhiteSpace(response.meta.RequestId)
                || response.errors == null
                || response.errors.Length == 0
                || string.IsNullOrWhiteSpace(response.message))
            {
                return false;
            }

            return response.errors
                .OfType<AppError>()
                .All(error =>
                    !string.IsNullOrWhiteSpace(error.Code)
                    && !string.IsNullOrWhiteSpace(error.Message)
                    && !string.IsNullOrWhiteSpace(error.UserMessage));
        }
    }
}
