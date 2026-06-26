using System.Globalization;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Ocr
{
    public static class RespuestaHistoricalOcrQualityEvaluator
    {
        public static decimal? CalculateMeanConfidence(string? tsv)
        {
            if (string.IsNullOrWhiteSpace(tsv))
            {
                return null;
            }

            var values = new List<decimal>();
            var lines = tsv.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length <= 1)
            {
                return null;
            }

            var headers = lines[0].Split('\t');
            var confIndex = Array.FindIndex(headers, h => string.Equals(h, "conf", StringComparison.OrdinalIgnoreCase));
            if (confIndex < 0)
            {
                return null;
            }

            foreach (var line in lines.Skip(1))
            {
                var parts = line.Split('\t');
                if (parts.Length <= confIndex)
                {
                    continue;
                }

                if (decimal.TryParse(parts[confIndex], NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
                    && value >= 0)
                {
                    values.Add(value);
                }
            }

            return values.Count == 0 ? null : Math.Round(values.Average(), 2);
        }

        public static bool Passes(string? text, decimal? meanConfidence, RespuestaHistoricalOcrOptions options)
        {
            if (string.IsNullOrWhiteSpace(text) || text.Trim().Length < Math.Max(1, options.MinTextLength))
            {
                return false;
            }

            return !meanConfidence.HasValue || meanConfidence.Value >= options.MinMeanConfidence;
        }
    }
}
