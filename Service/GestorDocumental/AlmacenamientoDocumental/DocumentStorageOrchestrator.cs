using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private readonly ILogger<DocumentStorageOrchestrator> _logger;

        public DocumentStorageOrchestrator(ILogger<DocumentStorageOrchestrator> logger)
        {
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

            // Pipeline futuro: validacion, transaccion, filesystem, xml y compensaciones.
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
