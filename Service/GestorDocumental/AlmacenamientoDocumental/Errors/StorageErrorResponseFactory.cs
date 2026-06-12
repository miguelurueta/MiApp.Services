using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors
{
    public static class StorageErrorResponseFactory
    {
        private static readonly Regex WindowsPathRegex = new(@"[A-Za-z]:\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UncPathRegex = new(@"\\\\[^\s""']+", RegexOptions.Compiled);
        private static readonly Regex UnixPathRegex = new(@"(?<=\s|^)/(var|mnt|tmp|home|etc|usr)/[^\s""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StackTraceRegex = new(@"\s+at\s+[\w\.<>\+]+\([^\)]*\)", RegexOptions.Compiled);
        private static readonly Regex SqlRegex = new(@"\b(SELECT|INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE)\b[\s\S]*", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SecretRegex = new(@"\b(password|pwd|token|authorization|bearer|cookie|connection\s*string)\b\s*[:=]\s*[^\s,;]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static AppResponses<T?> Build<T>(
            string code,
            string? requestId,
            string? field = null,
            string? technicalDetail = null,
            object? data = null)
        {
            var descriptor = StorageErrorCatalog.Resolve(code);
            var effectiveRequestId = EnsureRequestId(requestId);
            var technical = BuildTechnicalMessage(descriptor, effectiveRequestId, technicalDetail);

            return new AppResponses<T?>
            {
                success = false,
                message = technical,
                data = data is T typed ? typed : default,
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = effectiveRequestId
                },
                errors = new object[]
                {
                    ToAppError(descriptor, field)
                }
            };
        }

        public static AppResponses<T?> BuildValidation<T>(
            IReadOnlyList<StorageError>? storageErrors,
            string? requestId,
            string fallbackCode = StorageErrorCatalog.StorageValidationFailed,
            string? field = null)
        {
            var effectiveRequestId = EnsureRequestId(requestId);
            var sourceErrors = storageErrors == null || storageErrors.Count == 0
                ? new[] { new StorageError { Code = fallbackCode, Message = StorageErrorCatalog.Resolve(fallbackCode).TechnicalMessage } }
                : storageErrors;

            var appErrors = sourceErrors
                .Select(error =>
                {
                    var normalizedCode = StorageErrorCatalog.NormalizeValidationCode(error.Code, error.Message);
                    var descriptor = StorageErrorCatalog.Resolve(normalizedCode);
                    return (object)ToAppError(descriptor, error.Phase?.ToString() ?? field ?? descriptor.Phase);
                })
                .ToArray();

            var firstDescriptor = StorageErrorCatalog.Resolve(
                StorageErrorCatalog.NormalizeValidationCode(sourceErrors[0].Code, sourceErrors[0].Message));

            return new AppResponses<T?>
            {
                success = false,
                message = BuildTechnicalMessage(firstDescriptor, effectiveRequestId, sourceErrors[0].Message),
                data = default,
                meta = new AppMeta
                {
                    Status = firstDescriptor.MetaStatus,
                    RequestId = effectiveRequestId
                },
                errors = appErrors.Length == 0
                    ? new object[] { ToAppError(firstDescriptor, field) }
                    : appErrors
            };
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
            value = UncPathRegex.Replace(value, "[path]");
            value = UnixPathRegex.Replace(value, "[path]");
            value = StackTraceRegex.Replace(value, " [stacktrace]");
            value = SqlRegex.Replace(value, "[sql]");
            value = SecretRegex.Replace(value, "$1=[secret]");

            return value.Length <= 300 ? value : value.Substring(0, 300);
        }

        public static int ResolveHttpStatus(string code)
        {
            return StorageErrorCatalog.Resolve(code).HttpStatus;
        }

        private static AppError ToAppError(StorageErrorDescriptor descriptor, string? field)
        {
            return new AppError
            {
                Type = descriptor.Type,
                Code = descriptor.Code,
                Field = string.IsNullOrWhiteSpace(field) ? descriptor.Phase : field,
                Message = descriptor.UserMessage,
                UserMessage = descriptor.UserMessage
            };
        }

        private static string BuildTechnicalMessage(
            StorageErrorDescriptor descriptor,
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
