using MiApp.Services.Service.DocumentProcessing.Office.Extraction;
using MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico.DocumentExtraction.Office;

namespace MiApp.Services.Service.DocumentProcessing.Office.Conversion
{
    public interface IOfficeLegacyConverter
    {
        Task<OfficeLegacyConversionResult> ConvertToDocxAsync(
            OfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default);
    }

    public sealed class OfficeLegacyConversionResult
    {
        public bool Success { get; set; }
        public string? ConvertedFilePath { get; set; }
        public string? ErrorCode { get; set; }
        public string? ErrorMessage { get; set; }
        public string TerminalStatus { get; set; } = OfficeJobStatuses.Failed;

        public static OfficeLegacyConversionResult Ok(string convertedFilePath)
        {
            return new OfficeLegacyConversionResult
            {
                Success = true,
                ConvertedFilePath = convertedFilePath,
                TerminalStatus = OfficeJobStatuses.Ready
            };
        }

        public static OfficeLegacyConversionResult Fail(
            string errorCode,
            string errorMessage,
            string terminalStatus)
        {
            return new OfficeLegacyConversionResult
            {
                Success = false,
                ErrorCode = errorCode,
                ErrorMessage = errorMessage,
                TerminalStatus = terminalStatus
            };
        }
    }

    public sealed class OfficeLegacyConverter : IOfficeLegacyConverter
    {
        private readonly IRespuestaHistoricalLegacyDocConverter _legacyDocConverter;

        public OfficeLegacyConverter(IRespuestaHistoricalLegacyDocConverter legacyDocConverter)
        {
            _legacyDocConverter = legacyDocConverter;
        }

        public async Task<OfficeLegacyConversionResult> ConvertToDocxAsync(
            OfficeTextExtractionRequest request,
            CancellationToken cancellationToken = default)
        {
            if (!request.EnableLegacyConversion)
            {
                return OfficeLegacyConversionResult.Fail(
                    OfficeErrorCodes.LegacyConverterUnavailable,
                    "Conversion legacy Office deshabilitada para el perfil.",
                    OfficeJobStatuses.ConverterUnavailable);
            }

            var extension = NormalizeExtension(request.Extension);
            if (!string.Equals(extension, "doc", StringComparison.OrdinalIgnoreCase))
            {
                return OfficeLegacyConversionResult.Fail(
                    OfficeErrorCodes.LegacyConverterUnavailable,
                    "Conversion legacy controlada no disponible para este formato.",
                    OfficeJobStatuses.ConverterUnavailable);
            }

            var conversion = await _legacyDocConverter.ConvertToDocxAsync(new RespuestaHistoricalOfficeTextExtractionRequest
            {
                FilePath = request.FilePath,
                Extension = "." + extension,
                OperationId = request.OperationId,
                RequestId = request.RequestId,
                StableSourceId = request.StableSourceId,
                DocumentContextId = 0,
                IdDocumento = 0,
                MaxChars = request.MaxChars
            }, cancellationToken);

            if (!conversion.Success || string.IsNullOrWhiteSpace(conversion.ConvertedFilePath))
            {
                var isUnavailable = string.Equals(
                    conversion.ErrorCode,
                    "CTX_HIST_DOC_LEGACY_DOC_CONVERTER_UNAVAILABLE",
                    StringComparison.OrdinalIgnoreCase);

                return OfficeLegacyConversionResult.Fail(
                    isUnavailable ? OfficeErrorCodes.LegacyConverterUnavailable : OfficeErrorCodes.ExtractionFailed,
                    conversion.ErrorMessage ?? "Conversion Office legacy fallo.",
                    isUnavailable ? OfficeJobStatuses.ConverterUnavailable : OfficeJobStatuses.Failed);
            }

            return OfficeLegacyConversionResult.Ok(conversion.ConvertedFilePath);
        }

        private static string NormalizeExtension(string extension)
        {
            var value = extension.Trim().ToLowerInvariant();
            return value.StartsWith(".", StringComparison.Ordinal) ? value[1..] : value;
        }
    }
}
