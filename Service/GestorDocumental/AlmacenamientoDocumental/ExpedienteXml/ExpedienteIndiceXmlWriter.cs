using System.Xml;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.ExpedienteXml
{
    public sealed class ExpedienteIndiceXmlWriter : IExpedienteIndiceXmlWriter
    {
        private readonly ILogger<ExpedienteIndiceXmlWriter> _logger;

        public ExpedienteIndiceXmlWriter(ILogger<ExpedienteIndiceXmlWriter> logger)
        {
            _logger = logger;
        }

        public async Task<ExpedienteIndiceXmlUpdateResult> UpdateAsync(string rutaArchivoXml, ExpedienteIndiceXmlDocumentModel document)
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

            var tempPath = fullPath + ".tmp";
            var backupPath = fullPath + ".bak";
            var xml = new XmlDocument
            {
                PreserveWhitespace = true
            };

            xml.Load(fullPath);

            var ns = xml.DocumentElement?.NamespaceURI ?? string.Empty;
            var parent = xml.GetElementsByTagName("tipodocumentoFoliado")
                .OfType<XmlElement>()
                .FirstOrDefault();

            if (parent == null)
            {
                parent = xml.DocumentElement;
            }

            if (parent == null)
            {
                throw new InvalidOperationException("XML índice no tiene nodo raíz válido");
            }

            var nodoDocumento = xml.CreateElement("DocumentoIndizado", ns);

            Append(xml, nodoDocumento, "Id", document.IdRegistroProduccionDocumental.ToString(), ns);
            Append(xml, nodoDocumento, "Nombre_Documento", document.NombreDocumento, ns);
            Append(xml, nodoDocumento, "Tipologia_Documental", document.TipologiaDocumental, ns);
            Append(xml, nodoDocumento, "Fecha_Creacion_Documento", document.FechaDeclaracionDocumento.ToString("yyyy-MM-dd"), ns);
            Append(xml, nodoDocumento, "Fecha_Incorporacion_Expediente", document.FechaIncorporacionDocumento.ToString("yyyy-MM-dd"), ns);
            Append(xml, nodoDocumento, "Valor_Huella", document.ValorHuella, ns);
            Append(xml, nodoDocumento, "Funcion_Resumen", document.FuncionResumen, ns);
            Append(xml, nodoDocumento, "Orden_Documento_Expediente", document.OrdenDocumentoExpediente.ToString(), ns);
            Append(xml, nodoDocumento, "Pagina_Inicio", document.PaginaInicial.ToString(), ns);
            Append(xml, nodoDocumento, "Pagina_Fin", document.PaginaFinal.ToString(), ns);
            Append(xml, nodoDocumento, "Formato", document.Formato, ns);
            Append(xml, nodoDocumento, "Tamano", document.Tamano, ns);
            Append(xml, nodoDocumento, "Ruta_Documento", document.RutaDocumento, ns);
            Append(xml, nodoDocumento, "Numero_Folios", document.NumeroFolios.ToString(), ns);
            Append(xml, nodoDocumento, "Segundo_Nombre", document.SegundoNombreDocumento, ns);

            parent.AppendChild(nodoDocumento);
            xml.Save(tempPath);

            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);

            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }

            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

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

        private static void Append(XmlDocument xml, XmlElement parent, string name, string? value, string ns)
        {
            var child = xml.CreateElement(name, ns);
            child.InnerText = value ?? string.Empty;
            parent.AppendChild(child);
        }
    }
}
