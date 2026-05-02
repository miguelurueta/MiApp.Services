using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Exceptions;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Validation;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private readonly IStorageValidationPipeline _validationPipeline;
        private readonly ILogger<DocumentStorageOrchestrator> _logger;

        public DocumentStorageOrchestrator(
            IStorageValidationPipeline validationPipeline,
            ILogger<DocumentStorageOrchestrator> logger)
        {
            _validationPipeline = validationPipeline;
            _logger = logger;
        }

        public async Task<AlmacenarDocumentoResult> ExecuteAsync(StorageContext context)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (string.IsNullOrWhiteSpace(context.RequestId))
            {
                throw new ArgumentException("RequestId requerido", nameof(context));
            }

            _logger.LogInformation("Orchestrator iniciado requestId={RequestId}", context.RequestId);

            var validation = await _validationPipeline.ValidateAsync(context);
            if (!validation.IsValid)
            {
                throw new StorageValidationException(validation.Errors);
            }

            // Pipeline futuro: transaccion, filesystem, xml y compensaciones.
            await Task.CompletedTask;

            return new AlmacenarDocumentoResult
            {
                IdAlmacen = 0,
                IdRegistroProduccionDocumental = null,
                NombreArchivoFinal = string.Empty,
                RequestId = context.RequestId,
                Estado = StorageDocumentState.Pending
            };
        }
    }
}
