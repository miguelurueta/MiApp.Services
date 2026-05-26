using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento
{
    public sealed class EliminarDocumentoUseCase : IEliminarDocumentoUseCase
    {
        private readonly ILogger<EliminarDocumentoUseCase> _logger;
        private readonly IStorageDeleteRestrictionPipeline _restrictionPipeline;

        public EliminarDocumentoUseCase(
            ILogger<EliminarDocumentoUseCase> logger,
            IStorageDeleteRestrictionPipeline restrictionPipeline)
        {
            _logger = logger;
            _restrictionPipeline = restrictionPipeline;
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

                var restrictionResult = await _restrictionPipeline.EvaluateAsync(
                    new StorageDeleteRestrictionContext
                    {
                        IdAlmacen = request.IdAlmacen,
                        NombreGabinete = request.NombreGabinete?.Trim() ?? string.Empty,
                        SourceModule = request.SourceModule?.Trim() ?? string.Empty,
                        DefaultDbAlias = request.DefaultDbAlias?.Trim() ?? string.Empty,
                        UsuarioId = request.UsuarioId,
                        RequestId = requestId,
                        IpAddress = request.IpAddress?.Trim() ?? string.Empty
                    });

                if (!restrictionResult.CanDelete)
                {
                    return MapRestrictionBlocked(restrictionResult);
                }

                _logger.LogInformation(
                    "Delete boundary executed requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId}",
                    requestId,
                    request.IdAlmacen,
                    request.UsuarioId);

                // SCRUM-216 incorpora validación; la eliminación transaccional DB/FS se implementa en fase posterior.
                return new AppResponses<StorageDeleteResult?>
                {
                    success = false,
                    message = "Validación delete completada. Eliminación transaccional pendiente de implementación.",
                    data = null,
                    meta = new AppMeta { Status = "business" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Business",
                            Field = "delete",
                            Message = "DELETE_NOT_IMPLEMENTED"
                        }
                    ]
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete boundary unexpected failure idAlmacen={IdAlmacen}",
                    request?.IdAlmacen);

                return new AppResponses<StorageDeleteResult?>
                {
                    success = false,
                    message = "Error interno en API delete documental",
                    data = null,
                    meta = new AppMeta { Status = "error" },
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "delete",
                            Message = "Ocurrio un error no controlado en el use case de eliminar documento"
                        }
                    ]
                };
            }
        }

        private static AppResponses<StorageDeleteResult?> MapRestrictionBlocked(StorageDeleteRestrictionResult restrictionResult)
        {
            var first = restrictionResult.Errors.Count > 0 ? restrictionResult.Errors[0] : null;
            var status = first?.Code switch
            {
                "DELETE_RUNTIME_INVALID" => "validation",
                "DELETE_NOT_FOUND" => "not_found",
                "DELETE_FORBIDDEN_OWNER" => "forbidden",
                "DELETE_RADICADO_INVENTORY_BLOCKED" => "business",
                "DELETE_RULE_EXECUTION_FAILED" => "error",
                _ => "business"
            };

            var appErrors = restrictionResult.Errors
                .Select(error => new AppError
                {
                    Type = error.Type,
                    Field = error.Field ?? "delete",
                    Message = $"{error.Code}: {error.Message}"
                })
                .ToArray();

            return new AppResponses<StorageDeleteResult?>
            {
                success = false,
                message = first?.Message ?? "Eliminación documental bloqueada por reglas de validación",
                data = null,
                meta = new AppMeta { Status = status },
                errors = appErrors
            };
        }

        private static AppResponses<StorageDeleteResult?> Validation(string field, string message)
        {
            return new AppResponses<StorageDeleteResult?>
            {
                success = false,
                message = message,
                data = null,
                meta = new AppMeta { Status = "validation" },
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}
