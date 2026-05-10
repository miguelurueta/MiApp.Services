using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class AlmacenarDocumentoUseCase : IAlmacenarDocumentoUseCase
    {
        private readonly IDocumentStorageOrchestrator _orchestrator;
        private readonly IStorageLargeUploadService? _largeUploadService;
        private readonly ILogger<AlmacenarDocumentoUseCase> _logger;

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            IStorageLargeUploadService largeUploadService,
            ILogger<AlmacenarDocumentoUseCase> logger)
        {
            _orchestrator = orchestrator;
            _largeUploadService = largeUploadService;
            _logger = logger;
        }

        public AlmacenarDocumentoUseCase(
            IDocumentStorageOrchestrator orchestrator,
            ILogger<AlmacenarDocumentoUseCase> logger)
        {
            _orchestrator = orchestrator;
            _logger = logger;
        }

        public async Task<AppResponses<AlmacenarDocumentoResponse?>> ExecuteAsync(
            AlmacenarDocumentoRequest request,
            string defaultDbAlias,
            string usuario,
            int usuarioId,
            string? ipTrans = null)
        {
            var requestId = string.IsNullOrWhiteSpace(request?.RequestId)
                ? Guid.NewGuid().ToString("N")
                : request.RequestId.Trim();

            try
            {
                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "Alias requerido");
                }

                if (string.IsNullOrWhiteSpace(usuario))
                {
                    return Validation("usuario", "Usuario requerido");
                }

                if (usuarioId <= 0)
                {
                    return Validation("usuarioId", "UsuarioId invalido");
                }

                if (request.Documentos == null || request.Documentos.Count == 0)
                {
                    return Validation("documentos", "Debe existir al menos un documento");
                }

                if (string.IsNullOrWhiteSpace(request.NombreGabinete))
                {
                    return Validation("nombreGabinete", "NombreGabinete requerido");
                }

                if (string.IsNullOrWhiteSpace(request.RutaTemporalId))
                {
                    return Validation("rutaTemporalId", "RutaTemporalId requerido");
                }

                if (string.IsNullOrWhiteSpace(request.NombreDocumento))
                {
                    return Validation("nombreDocumento", "NombreDocumento requerido");
                }

                if (_largeUploadService != null)
                {
                    await _largeUploadService.EnsureCompletedAsync(
                        request.RutaTemporalId,
                        request.Documentos.Select(d => d.ArchivoTemporalId).ToList(),
                        usuarioId);
                }

                var command = new AlmacenarDocumentoCommand
                {
                    NombreGabinete = request.NombreGabinete,
                    RutaTemporalId = request.RutaTemporalId,
                    NombreDocumento = request.NombreDocumento,
                    RequestId = requestId,
                    Documentos = request.Documentos,
                    CamposIndexacion = request.CamposIndexacion,
                    Inventario = request.Inventario,
                    Trd = request.Trd,
                    Expediente = request.Expediente,
                    Workflow = request.Workflow,
                    FullText = request.FullText,
                    NumeroPaginasDeclaradas = request.NumeroPaginasDeclaradas
                };

                var context = new StorageContext
                {
                    DefaultDbAlias = defaultDbAlias.Trim(),
                    Usuario = usuario.Trim(),
                    UsuarioId = usuarioId,
                    RequestId = requestId,
                    NombreGabinete = command.NombreGabinete,
                    RutaTemporalId = command.RutaTemporalId,
                    NombreDocumento = command.NombreDocumento,
                    IpTrans = ipTrans,
                    ArchivosTemporales = command.Documentos
                        .Select(d => d.ArchivoTemporalId)
                        .Where(id => !string.IsNullOrWhiteSpace(id))
                        .ToList(),
                    Command = command
                };

                _logger.LogInformation(
                    "Inicio almacenamiento requestId={RequestId} usuarioId={UsuarioId}",
                    requestId,
                    usuarioId);

                var result = await _orchestrator.ExecuteAsync(context);

                var response = new AlmacenarDocumentoResponse
                {
                    IdAlmacen = result.IdAlmacen,
                    IdRegistroProduccionDocumental = result.IdRegistroProduccionDocumental,
                    NombreArchivoFinal = result.NombreArchivoFinal,
                    RequestId = requestId
                };

                return new AppResponses<AlmacenarDocumentoResponse?>
                {
                    success = true,
                    message = "OK",
                    data = response,
                    errors = Array.Empty<object>()
                };
            }
            catch (StorageValidationException ex)
            {
                return Validation("storage", "Error de validacion", ex.Errors);
            }
            catch (StorageTransactionException ex)
            {
                return Error("Error transaccional", ex.Message);
            }
            catch (StoragePhysicalException ex)
            {
                return Error("Error fisico (FS/XML)", ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error inesperado StorageEngine requestId={RequestId}", requestId);
                return Error("Error inesperado", ex.Message);
            }
        }

        private static AppResponses<AlmacenarDocumentoResponse?> Validation(
            string field,
            string message,
            IReadOnlyList<StorageError>? storageErrors = null)
        {
            var errors = new List<object>
            {
                new AppError { Type = "Validation", Field = field, Message = message }
            };

            if (storageErrors != null)
            {
                errors.AddRange(storageErrors.Select(e =>
                    (object)new AppError
                    {
                        Type = "Validation",
                        Field = e.Phase?.ToString() ?? "storage",
                        Message = $"{e.Code}: {e.Message}"
                    }));
            }

            return new AppResponses<AlmacenarDocumentoResponse?>
            {
                success = false,
                message = message,
                data = null,
                errors = errors.ToArray()
            };
        }

        private static AppResponses<AlmacenarDocumentoResponse?> Error(string message, string details)
        {
            return new AppResponses<AlmacenarDocumentoResponse?>
            {
                success = false,
                message = message,
                data = null,
                errors = new object[]
                {
                    new AppError { Type = "Exception", Field = "storage", Message = details }
                }
            };
        }
    }
}
