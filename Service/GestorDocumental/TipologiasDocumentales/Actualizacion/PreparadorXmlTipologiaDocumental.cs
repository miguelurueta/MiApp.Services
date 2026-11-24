using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Prepara un cambio puntual en una representación existente, sin incorporar documentos ni escribir archivos.</summary>
public interface IPreparadorXmlTipologiaDocumental
{
    /// <summary>Modifica solo el texto de la tipología del documento identificado por su inventario único.</summary>
    /// <param name="contenidoOriginal">Bytes del XML aplicable leídos bajo el control de concurrencia del caso de uso.</param>
    /// <param name="idRegistroProduccion">Identidad positiva del inventario acreditada por servidor.</param>
    /// <param name="descripcionTipologia">Descripción acreditada del destino; null retira el texto, sin borrar el campo.</param>
    /// <returns>Representación preparada o los bytes originales si el texto ya coincide; no acredita persistencia.</returns>
    /// <exception cref="RepresentacionTipologiaInvalidaException">XML inválido o identidad/campo ausentes, múltiples o con estructura incompatible.</exception>
    ResultadoPreparacionXmlTipologia PrepararCambioTipologiaXml(
        ReadOnlyMemory<byte> contenidoOriginal, long idRegistroProduccion, string? descripcionTipologia);
}

/// <summary>Conserva documentos, atributos y campos ajenos al valor de Tipologia_Documental.</summary>
public sealed class PreparadorXmlTipologiaDocumental : IPreparadorXmlTipologiaDocumental
{
    /// <summary>Valida la representación completa y prepara el único campo permitido del nodo existente.</summary>
    /// <param name="contenidoOriginal">XML original; nunca se interpreta como ruta ni se modifica en memoria del llamador.</param>
    /// <param name="idRegistroProduccion">ID positivo del inventario, distinto del ID del documento en gabinete.</param>
    /// <param name="descripcionTipologia">Texto acreditado por servidor o null para dejar la tipología vacía.</param>
    /// <returns>XML preparado en UTF-8; sin cambios conserva exactamente los bytes originales.</returns>
    /// <exception cref="RepresentacionTipologiaInvalidaException">La estructura no permite una sustitución única y segura.</exception>
    public ResultadoPreparacionXmlTipologia PrepararCambioTipologiaXml(
        ReadOnlyMemory<byte> contenidoOriginal, long idRegistroProduccion, string? descripcionTipologia)
    {
        try
        {
            if (idRegistroProduccion <= 0 || contenidoOriginal.IsEmpty)
                throw new RepresentacionTipologiaInvalidaException();

            using var entrada = new MemoryStream(contenidoOriginal.ToArray(), writable: false);
            using var lector = XmlReader.Create(entrada, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = 64L * 1024 * 1024,
                IgnoreWhitespace = false
            });
            var documento = XDocument.Load(lector, LoadOptions.PreserveWhitespace);
            var candidatos = documento.Descendants("DocumentoIndizado")
                .Where(nodo => nodo.Elements("Id").Any(id =>
                    long.TryParse(id.Value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var valor)
                    && valor == idRegistroProduccion))
                .Take(2).ToArray();
            if (candidatos.Length != 1) throw new RepresentacionTipologiaInvalidaException();
            var elegido = candidatos[0];
            var identificadores = elegido.Elements("Id").Take(2).ToArray();
            var tipologias = elegido.Elements("Tipologia_Documental").Take(2).ToArray();
            if (identificadores.Length != 1 || tipologias.Length != 1
                || identificadores[0].Nodes().Any(nodo => nodo is not XText)
                || elegido.Ancestors("DocumentoIndizado").Any()
                || elegido.Descendants("DocumentoIndizado").Any())
                throw new RepresentacionTipologiaInvalidaException();

            var tipologia = tipologias[0];
            if (tipologia.Nodes().Any(nodo => nodo is not XText))
                throw new RepresentacionTipologiaInvalidaException();
            var nuevoTexto = descripcionTipologia ?? string.Empty;
            XmlConvert.VerifyXmlChars(nuevoTexto);
            if (string.Equals(tipologia.Value, nuevoTexto, StringComparison.Ordinal))
                return new(contenidoOriginal.ToArray(), false);

            tipologia.Value = nuevoTexto;
            // Solo se serializa el DOM existente, sin reconstruir documentos, IDs ni índices.
            using var salida = new MemoryStream();
            using (var escritor = XmlWriter.Create(salida, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = false,
                OmitXmlDeclaration = documento.Declaration is null,
                NewLineHandling = NewLineHandling.Entitize
            }))
                documento.Save(escritor);
            return new(salida.ToArray(), true);
        }
        catch (XmlException causa)
        {
            throw new RepresentacionTipologiaInvalidaException(causa);
        }
        catch (ArgumentException causa)
        {
            throw new RepresentacionTipologiaInvalidaException(causa);
        }
    }
}
