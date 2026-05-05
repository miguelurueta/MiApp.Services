using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental
{
    public sealed class DocumentStorageOrchestrator : IDocumentStorageOrchestrator
    {
        private readonly ILogger<DocumentStorageOrchestrator> _logger;
        private readonly IStorageDocumentMetadataAnalyzer? _metadataAnalyzer;
        private readonly IStoragePathResolver? _pathResolver;

        public DocumentStorageOrchestrator(ILogger<DocumentStorageOrchestrator> logger)
            : this(logger, null, null)
        {
        }

        public DocumentStorageOrchestrator(
            ILogger<DocumentStorageOrchestrator> logger,
            IStorageDocumentMetadataAnalyzer? metadataAnalyzer,
            IStoragePathResolver? pathResolver)
        {
            _logger = logger;
            _metadataAnalyzer = metadataAnalyzer;
            _pathResolver = pathResolver;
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

            if (_metadataAnalyzer != null && _pathResolver != null && context.Command?.Documentos?.Count > 0)
            {
                var archivosOrigen = context.Command.Documentos
                    .Select(d => _pathResolver.GetTemporaryFilePath(context.RutaTemporalId, d.ArchivoTemporalId))
                    .ToList();

                context.PhysicalMetadata = await _metadataAnalyzer.AnalyzeAsync(context, archivosOrigen);
            }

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
