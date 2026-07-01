using MiApp.Services.Service.DocumentProcessing.Office.Extraction;

namespace MiApp.Services.Service.DocumentProcessing.Office.Quality
{
    public interface IOfficeTextQualityEvaluator
    {
        OfficeTextQualityResult Evaluate(OfficeTextQualityRequest request);
    }

    public sealed class OfficeTextQualityRequest
    {
        public string Text { get; set; } = string.Empty;
        public string FileExtension { get; set; } = string.Empty;
        public int MinimumTextLength { get; set; } = 3;
        public double MaxInvalidCharacterRatio { get; set; } = 0.15;
    }

    public sealed class OfficeTextQualityResult
    {
        public bool IsValid { get; set; }
        public int TextLength { get; set; }
        public double InvalidCharacterRatio { get; set; }
        public bool LooksBinary { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
    }

    public sealed class OfficeTextQualityEvaluator : IOfficeTextQualityEvaluator
    {
        public OfficeTextQualityResult Evaluate(OfficeTextQualityRequest request)
        {
            var text = request?.Text ?? string.Empty;
            var textLength = text.Trim().Length;
            if (textLength < Math.Max(1, request?.MinimumTextLength ?? 3))
            {
                return Fail(textLength, 0, false, "Texto Office vacio o insuficiente.");
            }

            var invalidCount = text.Count(IsInvalidCharacter);
            var ratio = text.Length == 0 ? 0 : (double)invalidCount / text.Length;
            var looksBinary = text.Any(ch => ch == '\0') || ratio > Math.Clamp(request?.MaxInvalidCharacterRatio ?? 0.15, 0.01, 0.95);
            if (looksBinary)
            {
                return Fail(textLength, ratio, true, "Texto Office con apariencia binaria o corrupta.");
            }

            return new OfficeTextQualityResult
            {
                IsValid = true,
                TextLength = textLength,
                InvalidCharacterRatio = ratio,
                LooksBinary = false
            };
        }

        private static bool IsInvalidCharacter(char value)
        {
            return char.IsControl(value)
                && value != '\r'
                && value != '\n'
                && value != '\t';
        }

        private static OfficeTextQualityResult Fail(
            int textLength,
            double ratio,
            bool looksBinary,
            string message)
        {
            return new OfficeTextQualityResult
            {
                IsValid = false,
                TextLength = textLength,
                InvalidCharacterRatio = ratio,
                LooksBinary = looksBinary,
                ErrorCode = OfficeErrorCodes.TextQualityLow,
                ErrorMessage = message
            };
        }
    }
}
