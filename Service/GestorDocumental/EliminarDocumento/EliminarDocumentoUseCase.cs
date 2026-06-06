using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Errors;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Orchestrator;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento
{
    public sealed class EliminarDocumentoUseCase : IEliminarDocumentoUseCase
    {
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
                    return DeleteErrorResponseFactory.Build<StorageDeleteResult>(
                        DeleteErrorCatalog.RuntimeInvalid,
                        null,
                        "request",
                        "Request requerido");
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
                    return DeleteErrorResponseFactory.BuildFromRestriction<StorageDeleteResult>(
                        restrictionResult,
                        requestId);
                }

                var transactionResult = await _orchestrator.ExecuteAsync(restrictionContext);
                if (!transactionResult.Success)
                {
                    return DeleteErrorResponseFactory.BuildFromTransaction<StorageDeleteResult>(
                        transactionResult,
                        requestId);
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

                return DeleteErrorResponseFactory.Build<StorageDeleteResult>(
                    DeleteErrorCatalog.Unexpected,
                    fallbackRequestId,
                    "delete",
                    ex.Message);
            }
        }
    }
}
