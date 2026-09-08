using System.Text.RegularExpressions;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.DocumentProcessing.Persistence
{
    public sealed class RespuestaHistoricalDocumentFragmentQualityGuard
    {
        private static readonly Regex RepetitiveNoiseRegex = new(@"(.)\1{80,}", RegexOptions.Compiled);

        public RespuestaHistoricalDocumentFragmentQualityResult Evaluate(string? text)
        {
            var normalized = text?.Trim() ?? string.Empty;
            if (normalized.Length == 0)
            {
                return Reject("CTX_HIST_DOC_TEXT_EMPTY", "Texto extraido vacio", normalized, 0, false);
            }

            if (normalized.Length < 12)
            {
                return Reject("CTX_HIST_DOC_TEXT_TOO_SHORT", "Texto extraido demasiado corto", normalized, 0, false);
            }

            var looksBinary = normalized.Any(c => c == '\0');
            if (looksBinary)
            {
                return Reject("CTX_HIST_DOC_TEXT_BINARY", "Texto extraido parece binario", normalized, 1, true);
            }

            var invalidRatio = CalculateInvalidCharacterRatio(normalized);
            if (invalidRatio > 0.15m)
            {
                return Reject("CTX_HIST_DOC_TEXT_CORRUPT_RATIO", "Texto extraido supera el umbral de caracteres invalidos", normalized, invalidRatio, false);
            }

            if (RepetitiveNoiseRegex.IsMatch(normalized))
            {
                return Reject("CTX_HIST_DOC_TEXT_REPETITIVE_NOISE", "Texto extraido contiene ruido repetitivo", normalized, invalidRatio, false);
            }

            return new RespuestaHistoricalDocumentFragmentQualityResult
            {
                IsAccepted = true,
                TextLength = normalized.Length,
                InvalidCharacterRatio = invalidRatio,
                LooksBinary = false
            };
        }

        private static RespuestaHistoricalDocumentFragmentQualityResult Reject(
            string code,
            string reason,
            string text,
            decimal invalidRatio,
            bool looksBinary)
        {
            return new RespuestaHistoricalDocumentFragmentQualityResult
            {
                IsAccepted = false,
                RejectionCode = code,
                RejectionReason = reason,
                TextLength = text.Length,
                InvalidCharacterRatio = invalidRatio,
                LooksBinary = looksBinary
            };
        }

        private static decimal CalculateInvalidCharacterRatio(string text)
        {
            if (text.Length == 0)
            {
                return 0;
            }

            var invalid = text.Count(c => char.IsControl(c) && c != '\r' && c != '\n' && c != '\t');
            return invalid == 0 ? 0 : decimal.Divide(invalid, text.Length);
        }
    }
}
