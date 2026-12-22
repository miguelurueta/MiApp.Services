using System.Globalization;
using System.Text;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr;

/// <summary>Ubica texto de una página acreditada en el resultado concatenado, sin duplicar su contenido.</summary>
/// <param name="NumeroPagina">Página física positiva contada desde uno.</param>
/// <param name="InicioCaracter">Posición UTF-16 global, contada desde cero.</param>
/// <param name="LongitudCaracteres">Caracteres de la página, incluidos sus separadores originales; cero si está vacía.</param>
public sealed record TramoPaginaOcr(int NumeroPagina, int InicioCaracter, int LongitudCaracteres);

/// <summary>Conserva procedencia de páginas del PDF resultante o del TSV real de Tesseract.</summary>
public static class ProcedenciaPaginasOcr
{
    /// <summary>Extrae texto por página del PDF y conserva exactamente la concatenación, separadores y límite históricos.</summary>
    /// <param name="rutaPdf">PDF ya producido y autorizado por el engine; no recibe rutas del consumidor del índice.</param>
    /// <param name="maximoCaracteres">Límite positivo de caracteres capturados.</param>
    /// <param name="cancelacion">Cancelación comprobada entre páginas.</param>
    /// <returns>Texto capturado y tramos físicos, incluidas páginas vacías antes de alcanzar el límite.</returns>
    public static (string Texto, IReadOnlyList<TramoPaginaOcr> Paginas) ExtraerTextoPdfPorPaginas(string rutaPdf,
        int maximoCaracteres, CancellationToken cancelacion = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximoCaracteres);
        using var reader = new PdfReader(rutaPdf);
        using var pdf = new PdfDocument(reader);
        var texto = new StringBuilder();
        var paginas = new List<TramoPaginaOcr>();
        for (var numero = 1; numero <= pdf.GetNumberOfPages(); numero++)
        {
            cancelacion.ThrowIfCancellationRequested();
            var inicio = texto.Length;
            var contenido = PdfTextExtractor.GetTextFromPage(pdf.GetPage(numero));
            if (!string.IsNullOrWhiteSpace(contenido))
            {
                var completo = contenido + Environment.NewLine;
                texto.Append(completo, 0, Math.Min(completo.Length, maximoCaracteres - inicio));
            }
            paginas.Add(new(numero, inicio, texto.Length - inicio));
            if (texto.Length >= maximoCaracteres) break;
        }
        return (texto.ToString(), paginas);
    }

    /// <summary>Relaciona los separadores originales del TXT con páginas nivel uno del TSV; una ambigüedad conserva procedencia desconocida.</summary>
    /// <param name="texto">TXT original de Tesseract, sin normalizar ni eliminar separadores.</param>
    /// <param name="tsv">TSV del mismo proceso; su encabezado y numeración física deben ser coherentes.</param>
    /// <returns>Tramos completos y consecutivos, o null cuando el proveedor no acredita un mapa consistente.</returns>
    public static IReadOnlyList<TramoPaginaOcr>? ObtenerPaginasTesseract(string texto, string tsv)
    {
        var lineas = tsv.Split('\n');
        if (lineas.Length == 0 || !lineas[0].StartsWith("level\tpage_num\t", StringComparison.Ordinal)) return null;
        var numeros = new List<int>();
        foreach (var linea in lineas.Skip(1))
        {
            var columnas = linea.TrimEnd('\r').Split('\t');
            if (columnas.Length < 2 || columnas[0] != "1") continue;
            if (!int.TryParse(columnas[1], NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
                || numero != numeros.Count + 1) return null;
            numeros.Add(numero);
        }
        if (numeros.Count == 0) return null;
        var separadores = texto.Select((caracter, posicion) => (caracter, posicion)).Where(x => x.caracter == '\f').Select(x => x.posicion).ToArray();
        if (separadores.Length != numeros.Count - 1 && !(separadores.Length == numeros.Count
            && string.IsNullOrWhiteSpace(texto[(separadores[^1] + 1)..]))) return null;
        var resultado = new List<TramoPaginaOcr>();
        var inicio = 0;
        for (var indice = 0; indice < numeros.Count; indice++)
        {
            var fin = indice == numeros.Count - 1 ? texto.Length : separadores[indice] + 1;
            resultado.Add(new(numeros[indice], inicio, fin - inicio)); inicio = fin;
        }
        return resultado;
    }
}
