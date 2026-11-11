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

        public static AppResponses<T?> BuildFromException<T>(string code, string? requestId, string stage, Exception exception)
        {
            // Preserve the public error code/message meaning; only controlled available causes are projected.
            var response = Build<T>(code, requestId, stage);
            var metadata = new Dictionary<string, object?> { ["Stage"] = stage, ["Operation"] = "StoreDocument" };
            var known = KnownCause(exception);
            metadata["TechnicalCode"] = known.Code;
            metadata["TechnicalDetail"] = known.Detail is null ? null : Sanitize(known.Detail);
            metadata["CompensationFailed"] = HasSecondary(exception);
            response.meta!.Metadata = metadata;
            return response;
        }
        /// <summary>Resuelve el código y detalle controlado de una causa reconocida en la cadena interna.</summary>
        /// <param name="exception">Fallo principal con sus causas internas.</param>
        /// <returns>Código y detalle seguros. Ambos son nulos cuando la causa no se reconoce.</returns>
        public static (string? Code, string? Detail) KnownCause(Exception exception)
        {
            for (Exception? current = exception; current is not null; current = current.InnerException) {
                if (current is MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud.StorageProcessingException processing) {
                    var detail = processing.Code switch {
                        "STORAGE_PROCESSING_DUPLICATE" => "Conflicto de unicidad al registrar el procesamiento.",
                        "STORAGE_PROCESSING_REVISION_CONFLICT" => "La revisión del procesamiento cambió durante la operación.",
                        "STORAGE_PROCESSING_PHYSICAL_CHANGED" => "El conjunto físico difiere de la versión esperada.",
                        "STORAGE_PROCESSING_PHYSICAL_INCOMPLETE" => "El conjunto físico requerido no está completo.",
                        "STORAGE_PROCESSING_PROFILE_INVALID" => "El perfil de procesamiento configurado no es válido o está inactivo.",
                        "STORAGE_PROCESSING_SCOPE_MISSING" => "No existe un ámbito de procesamiento configurado para la base.",
                        _ => null
                    };
                    if (detail is not null) return (processing.Code, detail);
                }
                if (current.GetType().FullName is "MySql.Data.MySqlClient.MySqlException" or "MySqlConnector.MySqlException") {
                    var number = current.GetType().GetProperty("Number")?.GetValue(current);
                    var detail = number is int n ? n switch {
                        1062 => "La base de datos rechazó una clave duplicada.",
                        1146 => "No existe una tabla requerida por la operación.",
                        1205 => "Se agotó el tiempo de espera por un bloqueo en la base de datos.",
                        1213 => "La base de datos detectó un conflicto de bloqueos.",
                        1452 => "La base de datos rechazó una referencia de clave foránea.",
                        _ => null
                    } : null;
                    if (detail is not null) return ("MYSQL_" + number, detail);
                }
            }
            return (null, null); // Unknown is not a generic code presented as a precise cause.
        }
        private static bool HasSecondary(Exception exception)
        {
            for (Exception? current = exception; current is not null; current = current.InnerException)
                if (current.Data.Contains("StorageCompensationSecondary") || current.Data.Contains("StoragePhysicalCompensationSecondary")) return true;
            return false;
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
