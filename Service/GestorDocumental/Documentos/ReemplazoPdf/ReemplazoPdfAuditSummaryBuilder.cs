using System.Xml.Linq;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ReemplazoPdf
{
    public static class ReemplazoPdfAuditSummaryBuilder
    {
        public static string BuildAnnotatedPagesHumanSummary(
            string nombreGabinete,
            long idDocumento,
            IReadOnlyList<int> paginasReemplazadas,
            ReemplazoPdfStorageReplacementResult replacement,
            bool sourceDocumentHashValidated,
            bool sourcePageGeometryValidated,
            bool sourcePageFingerprintValidated)
        {
            var paginas = paginasReemplazadas.Count == 0
                ? "sin paginas informadas"
                : string.Join(", ", paginasReemplazadas.OrderBy(x => x));

            var antiDesfase = sourceDocumentHashValidated || sourcePageGeometryValidated || sourcePageFingerprintValidated
                ? " Validacion anti-desfase aplicada."
                : string.Empty;

            return $"Se reemplazaron las paginas {paginas} del documento {idDocumento} en el gabinete {nombreGabinete}. Respaldo: {replacement.RutaRespaldo}. Hash anterior: {replacement.HashAnteriorSha256}. Hash nuevo: {replacement.HashNuevoSha256}.{antiDesfase}";
        }

        public static string BuildAnnotatedPagesXmlSummary(
            string nombreGabinete,
            long idDocumento,
            IReadOnlyList<int> paginasReemplazadas,
            ReemplazoPdfStorageReplacementResult replacement,
            bool passwordOriginalSuministrado,
            bool pdfFinalReencriptado,
            bool sourceDocumentHashValidated,
            bool sourcePageGeometryValidated,
            bool sourcePageFingerprintValidated)
        {
            var document = new XElement(
                "reemplazoPdf",
                new XAttribute("modo", "REEMPLAZO_PAGINAS_PDF_ANOTADAS"),
                new XElement(
                    "documento",
                    new XAttribute("gabinete", nombreGabinete),
                    new XAttribute("idDocumento", idDocumento)),
                new XElement(
                    "paginas",
                    paginasReemplazadas.OrderBy(x => x).Select(x => new XElement("pagina", x))),
                new XElement(
                    "resultado",
                    new XAttribute("rutaRespaldo", replacement.RutaRespaldo),
                    new XAttribute("tamanoAnterior", replacement.TamanoAnteriorBytes),
                    new XAttribute("tamanoNuevo", replacement.TamanoNuevoBytes),
                    new XAttribute("hashAnterior", replacement.HashAnteriorSha256),
                    new XAttribute("hashNuevo", replacement.HashNuevoSha256)),
                new XElement(
                    "validaciones",
                    new XAttribute("passwordOriginalSuministrado", passwordOriginalSuministrado),
                    new XAttribute("pdfFinalReencriptado", pdfFinalReencriptado),
                    new XAttribute("sourceDocumentHashValidated", sourceDocumentHashValidated),
                    new XAttribute("sourcePageGeometryValidated", sourcePageGeometryValidated),
                    new XAttribute("sourcePageFingerprintValidated", sourcePageFingerprintValidated)));

            return document.ToString(SaveOptions.DisableFormatting);
        }
    }
}
