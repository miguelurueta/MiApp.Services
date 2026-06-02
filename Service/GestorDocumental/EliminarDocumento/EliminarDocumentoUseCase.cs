using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Orchestrator;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento
{
    public sealed class EliminarDocumentoUseCase : IEliminarDocumentoUseCase
    {
        private static readonly Regex WindowsPathRegex =
            new(@"[A-Za-z]:\\[^ \r\n\t|]+", RegexOptions.Compiled);
        private static readonly Regex UnixPathRegex =
            new(@"/[^ \r\n\t|]+", RegexOptions.Compiled);

        private readonly ILogger<EliminarDocumentoUseCase> _logger;
        private readonly IStorageDeleteRestrictionPipeline _restrictionPipeline;
        private readonly IStorageDeleteOrchestrator _orchestrator;

        public EliminarDocumentoUseCase(
            ILogger<EliminarDocumentoUseCase> logger,
            IStorageDeleteRestrictionPipeline restrictionPipeline,
            IStorageDeleteOrchestrator orchestrator)
        {
            _logger = logger;
            _restrictionPipeline = restrictionPipeline;
            _orchestrator = orchestrator;
        }

        public async Task<AppResponses<StorageDeleteResult?>> ExecuteAsync(StorageDeleteRequest request)
        {
            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                var requestId = string.IsNullOrWhiteSpace(request.RequestId)
                    ? Guid.NewGuid().ToString("N")
                    : request.RequestId.Trim();

                var restrictionContext = new StorageDeleteRestrictionContext
                {
                    IdAlmacen = request.IdAlmacen,
                    NombreGabinete = request.NombreGabinete?.Trim() ?? string.Empty,
                    SourceModule = request.SourceModule?.Trim() ?? string.Empty,
                    DefaultDbAlias = request.DefaultDbAlias?.Trim() ?? string.Empty,
                    WorkflowDbAlias = request.WorkflowDbAlias?.Trim() ?? string.Empty,
                    UsuarioId = request.UsuarioId,
                    RequestId = requestId,
                    IpAddress = request.IpAddress?.Trim() ?? string.Empty,
                    UsuarioLogin = request.UsuarioLogin?.Trim().ToUpperInvariant() ?? string.Empty
                };

                var restrictionResult = await _restrictionPipeline.EvaluateAsync(restrictionContext);

                if (!restrictionResult.CanDelete)
                {
                    return MapRestrictionBlocked(restrictionResult, requestId);
                }

                var transactionResult = await _orchestrator.ExecuteAsync(restrictionContext);
                if (!transactionResult.Success)
                {
                    return MapTransactionError(transactionResult, requestId);
                }

                _logger.LogInformation(
                    "Delete completed requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId} code={Code}",
                    requestId,
                    request.IdAlmacen,
                    request.UsuarioId,
                    transactionResult.Code);

                return new AppResponses<StorageDeleteResult?>
                {
                    success = true,
                    message = transactionResult.Message,
                    data = new StorageDeleteResult
                    {
                        IdAlmacen = request.IdAlmacen,
                        Deleted = true,
                        RequestId = requestId
                    },
                    meta = new AppMeta
                    {
                        Status = "success",
                        RequestId = requestId
                    },
                    errors = Array.Empty<AppError>()
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete boundary unexpected failure idAlmacen={IdAlmacen}",
                    request?.IdAlmacen);

                var fallbackRequestId = string.IsNullOrWhiteSpace(request?.RequestId)
                    ? Guid.NewGuid().ToString("N")
                    : request.RequestId.Trim();

                return new AppResponses<StorageDeleteResult?>
                {
                    success = false,
                    message = $"Delete failed ({fallbackRequestId}): Error interno en API delete documental",
                    data = null,
                    meta = new AppMeta
                    {
                        Status = "error",
                        RequestId = fallbackRequestId
                    },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Code = "DEL-INT-UNEXPECTED",
                            Field = "delete",
                            Message = "Ocurrio un error no controlado en el proceso de eliminacion",
                            UserMessage = "Ocurrio un error no controlado en el proceso de eliminacion"
                        }
                    ]
                };
            }
        }

        private static AppResponses<StorageDeleteResult?> MapRestrictionBlocked(
            StorageDeleteRestrictionResult restrictionResult,
            string requestId)
        {
            var first = restrictionResult.Errors.Count > 0 ? restrictionResult.Errors[0] : null;
            var status = first?.Code switch
            {
                "DELETE_RUNTIME_INVALID" => "validation",
                "DELETE_NOT_FOUND" => "not_found",
                "DELETE_FORBIDDEN_OWNER" => "forbidden",
                "DEL-BIZ-SHARED-ACTIVE" => "business",
                "DEL-BIZ-PRODUCTION-RADICADO-ACTIVE" => "business",
                "DELETE_RADICADO_INVENTORY_BLOCKED" => "business",
                "DELETE_RULE_EXECUTION_FAILED" => "error",
                _ => "business"
            };

            var appErrors = restrictionResult.Errors
                .Select(error => new AppError
                {
                    Type = error.Type,
                    Code = error.Code,
                    Field = error.Field ?? "delete",
                    Message = error.Message,
                    UserMessage = error.Message
                })
                .ToArray();

            return new AppResponses<StorageDeleteResult?>
            {
                success = false,
                message = first == null
                    ? $"Delete blocked: regla de validación no especificada | requestId={requestId}"
                    : SanitizeTechnicalMessage($"Delete blocked: {first.Code} | requestId={requestId} | {first.Message}"),
                data = null,
                meta = new AppMeta
                {
                    Status = status,
                    RequestId = requestId
                },
                errors = appErrors
            };
        }

        private static AppResponses<StorageDeleteResult?> MapTransactionError(
            StorageDeleteTransactionResult result,
            string requestId)
        {
            var status = result.Code switch
            {
                "DELETE_ALREADY_REMOVED" => "business",
                "DELETE_DB_LOCK_FAILED" => "business",
                "DELETE_DB_CONCURRENCY_CONFLICT" => "business",
                "DELETE_DB_INCONSISTENT_STATE" => "business",
                "DELETE_COMPENSATION_EXECUTED" => "business",
                "DELETE_PHYSICAL_PATH_INVALID" => "business",
                "DELETE_PHYSICAL_INVALID_REPORT" => "business",
                "DELETE_PHYSICAL_SKIPPED_DB_NOT_COMMITTED" => "business",
                "DEL-FS-COMPENSATION-PERSISTED" => "business",
                "DELETE_DB_MUTATION_FAILED" => "error",
                "DELETE_DB_ROLLBACK_FAILED" => "error",
                "DELETE_COMPENSATION_FAILED" => "error",
                "DELETE_PHYSICAL_FAILED" => "error",
                "DEL-FS-COMPENSATION-FAILED" => "error",
                _ => "error"
            };

            var errorType = status == "business" ? "Business" : "Exception";

            return new AppResponses<StorageDeleteResult?>
            {
                success = false,
                message = SanitizeTechnicalMessage($"Delete failed: {result.Code} | requestId={requestId} | {result.Message}"),
                data = null,
                meta = new AppMeta
                {
                    Status = status,
                    RequestId = requestId
                },
                errors =
                [
                    new AppError
                    {
                        Type = errorType,
                        Code = result.Code,
                        Field = "delete",
                        Message = result.Message,
                        UserMessage = result.Message
                    }
                ]
            };
        }

        private static AppResponses<StorageDeleteResult?> Validation(string field, string message)
        {
            var requestId = Guid.NewGuid().ToString("N");
            return new AppResponses<StorageDeleteResult?>
            {
                success = false,
                message = message,
                data = null,
                meta = new AppMeta
                {
                    Status = "validation",
                    RequestId = requestId
                },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Code = "DELETE_RUNTIME_INVALID",
                        Field = field,
                        Message = message,
                        UserMessage = message
                    }
                ]
            };
        }

        private static string SanitizeTechnicalMessage(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            var sanitized = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();
            sanitized = WindowsPathRegex.Replace(sanitized, "[REDACTED_PATH]");
            sanitized = UnixPathRegex.Replace(sanitized, "[REDACTED_PATH]");
            return sanitized;
        }
    }
}
