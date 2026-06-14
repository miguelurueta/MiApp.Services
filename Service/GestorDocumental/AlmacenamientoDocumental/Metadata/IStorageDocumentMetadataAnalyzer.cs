using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using Microsoft.Extensions.Logging;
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
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;

using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public interface IStorageDocumentMetadataAnalyzer
    {
        Task<StorageDocumentPhysicalMetadata> AnalyzeAsync(
            StorageContext context,
            IReadOnlyList<string> archivosOrigen);
    }

    public sealed class StorageDocumentMetadataAnalyzer : IStorageDocumentMetadataAnalyzer
    {
        private readonly IStoragePageCountReader _pageCountReader;
        private readonly IStorageSizeFormatter _sizeFormatter;
        private readonly ILogger<StorageDocumentMetadataAnalyzer> _logger;

        public StorageDocumentMetadataAnalyzer(
            IStoragePageCountReader pageCountReader,
            IStorageSizeFormatter sizeFormatter,
            ILogger<StorageDocumentMetadataAnalyzer> logger)
        {
            _pageCountReader = pageCountReader;
            _sizeFormatter = sizeFormatter;
            _logger = logger;
        }

        public async Task<StorageDocumentPhysicalMetadata> AnalyzeAsync(
            StorageContext context,
            IReadOnlyList<string> archivosOrigen)
        {
            if (context == null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            if (context.Command == null)
            {
                throw new InvalidOperationException("StorageContext no contiene command");
            }

            if (archivosOrigen == null || archivosOrigen.Count == 0)
            {
                throw new InvalidOperationException("No existen archivos para analizar");
            }

            var perfContext = new StoragePerfContext
            {
                RequestId = context.RequestId,
                NombreGabinete = context.NombreGabinete,
                UsuarioId = context.UsuarioId,
                IdExpediente = context.Command?.StorageExpediente?.IdExpediente
            };

            return await StorageStageTimer.MeasureAsync(
                _logger,
                "metadata.total",
                perfContext,
                async () =>
                {
                    long totalBytes = 1024;
                    foreach (var file in archivosOrigen)
                    {
                        await StorageStageTimer.MeasureAsync(
                            _logger,
                            "metadata.fileExists",
                            perfContext,
                            () =>
                            {
                                if (!File.Exists(file))
                                {
                                    throw new FileNotFoundException("Archivo no encontrado");
                                }

                                return Task.CompletedTask;
                            });

                        totalBytes += StorageStageTimer.Measure(
                            _logger,
                            "metadata.fileSize",
                            perfContext,
                            () => new FileInfo(file).Length);
                    }

            var principal = archivosOrigen[0];
            var formato = Path.GetExtension(principal).ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(formato))
            {
                formato = context.Command.StorageDocumentos.FirstOrDefault()?.Extension?.Trim().ToUpperInvariant() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(formato) && !formato.StartsWith('.'))
                {
                    formato = "." + formato;
                }
            }

            if (string.IsNullOrWhiteSpace(formato))
            {
                throw new InvalidOperationException("No fue posible determinar formato del archivo principal");
            }

            var pagesFromFile = await StorageStageTimer.MeasureAsync(
                _logger,
                "metadata.pageCount",
                perfContext,
                () => _pageCountReader.TryReadPageCountAsync(principal));
            var paginasFallback = StorageStageTimer.Measure(
                _logger,
                "metadata.pageFallback",
                perfContext,
                () =>
                {
                    var fallback = context.Command.NumeroPaginasDeclaradas;
                    if (fallback <= 0)
                    {
                        fallback = context.Command.StorageDocumentos?.Sum(d => d.NumeroPaginas) ?? 0;
                    }

                    return fallback;
                });

            var paginas = pagesFromFile ?? paginasFallback;
            if (paginas <= 0)
            {
                throw new InvalidOperationException("No fue posible determinar número de páginas");
            }

            var tamanoLegacy = _sizeFormatter.FormatLegacy(totalBytes);

            _logger.LogInformation(
                "Metadata física calculada requestId={requestId} formato={formato} paginas={paginas} paginasArchivo={paginasArchivo} totalBytes={totalBytes} tamanoLegacy={tamanoLegacy}",
                context.RequestId,
                formato,
                paginas,
                pagesFromFile.HasValue,
                totalBytes,
                tamanoLegacy);

                    return new StorageDocumentPhysicalMetadata
                    {
                        TotalBytes = totalBytes,
                        TamanoLegacy = tamanoLegacy,
                        Formato = formato,
                        NumeroPaginas = paginas,
                        PaginasCalculadasDesdeArchivo = pagesFromFile.HasValue
                    };
                });
        }
    }
}
