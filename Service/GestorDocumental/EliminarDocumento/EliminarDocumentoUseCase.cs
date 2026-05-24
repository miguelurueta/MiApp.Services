using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento
{
    public sealed class EliminarDocumentoUseCase : IEliminarDocumentoUseCase
    {
        private readonly ILogger<EliminarDocumentoUseCase> _logger;

        public EliminarDocumentoUseCase(ILogger<EliminarDocumentoUseCase> logger)
        {
            _logger = logger;
        }

        public Task<AppResponses<StorageDeleteResult?>> ExecuteAsync(StorageDeleteRequest request)
        {
            try
            {
                if (request == null)
                {
                    return Task.FromResult(Validation("request", "Request requerido"));
                }

                if (request.IdAlmacen <= 0)
                {
                    return Task.FromResult(Validation("idAlmacen", "Debe ser mayor a cero"));
                }

                if (string.IsNullOrWhiteSpace(request.DefaultDbAlias))
                {
                    return Task.FromResult(Validation("defaulalias", "Claim defaulalias requerido"));
                }

                if (request.UsuarioId <= 0)
                {
                    return Task.FromResult(Validation("usuarioid", "Claim usuarioid invalido"));
                }

                var requestId = string.IsNullOrWhiteSpace(request.RequestId)
                    ? Guid.NewGuid().ToString("N")
                    : request.RequestId.Trim();

                _logger.LogInformation(
                    "Delete boundary executed requestId={RequestId} idAlmacen={IdAlmacen} usuarioId={UsuarioId}",
                    requestId,
                    request.IdAlmacen,
                    request.UsuarioId);

                // SCRUM-215 only delivers the API boundary. DB/FS delete flow is implemented in later tickets.
                return Task.FromResult(new AppResponses<StorageDeleteResult?>
                {
                    success = false,
                    message = "Delete documental pendiente de implementación transaccional",
                    data = null,
                    meta = new AppMeta { Status = "business" },
                    errors =
                    [
                        new
                        {
                            Type = "Business",
                            Code = "DELETE_NOT_IMPLEMENTED",
                            Message = "La eliminación documental DB/FS se implementa en fases posteriores."
                        }
                    ]
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Delete boundary unexpected failure idAlmacen={IdAlmacen}",
                    request?.IdAlmacen);

                return Task.FromResult(new AppResponses<StorageDeleteResult?>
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
                });
            }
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
