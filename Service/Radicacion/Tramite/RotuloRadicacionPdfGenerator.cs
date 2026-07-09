using iText.Kernel.Geom;
using iText.Kernel.Pdf;
using iText.Layout;
using iText.Layout.Element;
using MiApp.Models.Models.Radicacion.Tramite;

namespace MiApp.Services.Service.Radicacion.Tramite
{
    public interface IRotuloRadicacionPdfGenerator
    {
        byte[] Generate(RotuloRadicacionData data);
    }

    public sealed class RotuloRadicacionPdfGenerator : IRotuloRadicacionPdfGenerator
    {
        private const float LegacyPageSizePoints = 283f;

        public byte[] Generate(RotuloRadicacionData data)
        {
            if (data == null)
            {
                throw new InvalidOperationException("Datos de rotulo requeridos");
            }

            using var stream = new MemoryStream();
            using var writer = new PdfWriter(stream);
            using var pdf = new PdfDocument(writer);
            using var document = new Document(pdf, new PageSize(LegacyPageSizePoints, LegacyPageSizePoints));

            document.SetMargins(10, 10, 10, 10);
            document.Add(new Paragraph($"Radicado: {data.ConsecutivoRadicado}".ToUpperInvariant()).SetFontSize(9));

            if (!string.IsNullOrWhiteSpace(data.CodigoBarras))
            {
                document.Add(new Paragraph($"Codigo barras: {data.CodigoBarras}".ToUpperInvariant()).SetFontSize(8));
            }

            foreach (var campo in data.Campos.OrderBy(x => x.OrdenCampo))
            {
                var valor = NormalizeValue(campo.Valor, campo.MaxNumeroCaracteres);
                document.Add(new Paragraph($"{campo.CampoPlantilla}: {valor}".ToUpperInvariant()).SetFontSize(ResolveFontSize(campo)));
            }

            document.Close();
            return stream.ToArray();
        }

        private static float ResolveFontSize(RotuloRadicacionCampo campo)
        {
            if (campo.TamanoLetra.HasValue && campo.TamanoLetra.Value >= 6 && campo.TamanoLetra.Value <= 18)
            {
                return campo.TamanoLetra.Value;
            }

            return 8f;
        }

        private static string NormalizeValue(string? value, int? maxLength)
        {
            var normalized = value?.Trim() ?? string.Empty;
            if (maxLength.HasValue && maxLength.Value > 0 && normalized.Length > maxLength.Value)
            {
                return normalized[..maxLength.Value];
            }

            return normalized;
        }
    }
}
