using System.Globalization;
using System.Collections.Concurrent;
using System.Text;
using System.Xml;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Observability;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public sealed class ExpedienteIndiceXmlWriter : IExpedienteIndiceXmlWriter
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> FileLocks = new(StringComparer.OrdinalIgnoreCase);
        private readonly ILogger<ExpedienteIndiceXmlWriter> _logger;

        public ExpedienteIndiceXmlWriter(ILogger<ExpedienteIndiceXmlWriter> logger)
        {
            _logger = logger;
        }

        public async Task<ExpedienteIndiceXmlUpdateResult> UpdateAsync(
            string rutaArchivoXml,
            ExpedienteIndiceXmlDocumentModel document,
            StoragePerfContext? perfContext = null)
        {
            if (string.IsNullOrWhiteSpace(rutaArchivoXml))
            {
                throw new InvalidOperationException("RutaArchivoXml requerida");
            }

            if (document == null)
            {
                throw new ArgumentNullException(nameof(document));
            }

            var fullPath = Path.GetFullPath(rutaArchivoXml.Trim());
            if (!File.Exists(fullPath))
            {
                throw new FileNotFoundException("Archivo XML índice no existe", fullPath);
            }

            var fileLock = FileLocks.GetOrAdd(fullPath, _ => new SemaphoreSlim(1, 1));
            await fileLock.WaitAsync();
            try
            {
            var tempPath = fullPath + ".tmp";
            var backupPath = fullPath + ".bak";
            var xml = new XmlDocument
            {
                PreserveWhitespace = false
            };

            var effectiveContext = perfContext ?? new StoragePerfContext
            {
                IdExpediente = document.IdExpediente
            };

            StorageStageTimer.Measure(
                _logger,
                "xmlIndice.loadXml",
                effectiveContext,
                () => xml.Load(fullPath));

            var parent = StorageStageTimer.Measure(
                _logger,
                "xmlIndice.findParent",
                effectiveContext,
                () => xml.GetElementsByTagName("tipodocumentoFoliado")
                    .OfType<XmlElement>()
                    .FirstOrDefault() ?? xml.DocumentElement);

            if (parent == null)
            {
                throw new InvalidOperationException("XML índice no tiene nodo raíz válido");
            }

            var ordenDocumento = StorageStageTimer.Measure(
                _logger,
                "xmlIndice.nextOrder",
                effectiveContext,
                () => document.OrdenDocumentoExpediente > 0
                    ? document.OrdenDocumentoExpediente
                    : GetNextOrdenDocumento(parent));

            var nodoDocumento = xml.CreateElement("DocumentoIndizado", string.Empty);

            StorageStageTimer.Measure(
                _logger,
                "xmlIndice.appendNode",
                effectiveContext,
                () =>
                {
                    Append(xml, nodoDocumento, "Id", document.IdRegistroProduccionDocumental.ToString(CultureInfo.InvariantCulture));
                    Append(xml, nodoDocumento, "Nombre_Documento", NormalizeFileName(document.NombreDocumento));
                    Append(xml, nodoDocumento, "Tipologia_Documental", document.TipologiaDocumental);
                    Append(xml, nodoDocumento, "Fecha_Incorporacion_Expediente", document.FechaIncorporacionDocumento.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                    Append(xml, nodoDocumento, "Valor_Huella", document.ValorHuella);
                    Append(xml, nodoDocumento, "Funcion_Resumen", document.FuncionResumen);
                    Append(xml, nodoDocumento, "Orden_Documento_Expediente", ordenDocumento.ToString(CultureInfo.InvariantCulture));
                    Append(xml, nodoDocumento, "Pagina_Inicio", document.PaginaInicial.ToString(CultureInfo.InvariantCulture));
                    Append(xml, nodoDocumento, "Pagina_Fin", document.PaginaFinal.ToString(CultureInfo.InvariantCulture));
                    Append(xml, nodoDocumento, "Formato", NormalizeExtension(document.Formato));
                    Append(xml, nodoDocumento, "Tamano", NormalizeTamano(document.Tamano));

                    parent.AppendChild(nodoDocumento);
                });

            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                IndentChars = "  ",
                NewLineChars = "\r\n",
                NewLineHandling = NewLineHandling.Replace
            };

            StorageStageTimer.Measure(
                _logger,
                "xmlIndice.writeTemp",
                effectiveContext,
                () =>
                {
                    using (var writer = XmlWriter.Create(tempPath, settings))
                    {
                        xml.Save(writer);
                    }
                });

            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            StorageStageTimer.Measure(
                _logger,
                "xmlIndice.replaceFile",
                effectiveContext,
                () => File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true));

            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            StorageStageTimer.Measure(
                _logger,
                "xmlIndice.deleteBackup",
                effectiveContext,
                () =>
                {
                    if (File.Exists(backupPath))
                    {
                        File.Delete(backupPath);
                    }
                });

            _logger.LogInformation(
                "XML índice expediente actualizado idExpediente={IdExpediente} idRegistro={IdRegistro}",
                document.IdExpediente,
                document.IdRegistroProduccionDocumental);

            await Task.CompletedTask;

            return new ExpedienteIndiceXmlUpdateResult
            {
                Updated = true,
                RutaArchivoXml = fullPath,
                Estado = "UPDATED"
            };
            }
            finally
            {
                fileLock.Release();
            }
        }

        private static int GetNextOrdenDocumento(XmlElement parent)
        {
            var max = 0;
            foreach (var node in parent.GetElementsByTagName("Orden_Documento_Expediente").OfType<XmlElement>())
            {
                if (int.TryParse(node.InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) && value > max)
                {
                    max = value;
                }
            }

            return max + 1;
        }

        private static void Append(XmlDocument xml, XmlElement parent, string name, string? value)
        {
            var child = xml.CreateElement(name, string.Empty);
            child.InnerText = value ?? string.Empty;
            parent.AppendChild(child);
        }

        private static string NormalizeTamano(string? tamano)
        {
            return (tamano ?? string.Empty).Replace(',', '.');
        }

        private static string NormalizeFileName(string? fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            var ext = Path.GetExtension(fileName);
            if (string.IsNullOrWhiteSpace(ext))
            {
                return fileName;
            }

            return Path.GetFileNameWithoutExtension(fileName) + ext.ToUpperInvariant();
        }

        private static string NormalizeExtension(string? extension)
        {
            if (string.IsNullOrWhiteSpace(extension))
            {
                return string.Empty;
            }

            return extension.StartsWith(".", StringComparison.Ordinal)
                ? extension.ToUpperInvariant()
                : $".{extension.ToUpperInvariant()}";
        }
    }
}
