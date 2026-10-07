using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.InstrumentosArchivisticos;

public static class InstrumentoArchivisticoErrorCatalog
{
    public const string ScopeUnresolved = "INSTRUMENTO_SCOPE_UNRESOLVED";
    public const string IdInvalid = "INSTRUMENTO_ID_INVALID";
    public const string NotFound = "INSTRUMENTO_NOT_FOUND";
    public const string ListFailed = "INSTRUMENTO_LIST_FAILED";
    public const string ReadFailed = "INSTRUMENTO_READ_FAILED";
    public const string SeriesListFailed = "INSTRUMENTO_SERIES_LIST_FAILED";
    public const string SubSeriesListFailed = "INSTRUMENTO_SUBSERIES_LIST_FAILED";
    public const string CyclesListFailed = "INSTRUMENTO_CYCLES_LIST_FAILED";
    public const string ContextUnresolved = "INSTRUMENTO_CONTEXT_UNRESOLVED";
    public const string SeriesIdInvalid = "INSTRUMENTO_SERIE_ID_INVALID";
    public const string SubSeriesIdInvalid = "INSTRUMENTO_SUBSERIE_ID_INVALID";
    public const string FechaBaseRequired = "INSTRUMENTO_FECHA_BASE_REQUIRED";
    public const string FechaBaseInvalid = "INSTRUMENTO_FECHA_BASE_INVALID";
    public const string SeriesNotFound = "INSTRUMENTO_SERIE_NOT_FOUND";
    public const string SubSeriesNotFound = "INSTRUMENTO_SUBSERIE_NOT_FOUND";
    public const string TypeUnsupported = "INSTRUMENTO_TYPE_UNSUPPORTED";
    public const string RetentionReadFailed = "INSTRUMENTO_RETENCION_READ_FAILED";

    private static readonly IReadOnlyDictionary<string, InstrumentoArchivisticoErrorDescriptor> Items =
        new[]
        {
            D(ScopeUnresolved, "Security", "scope", "No fue posible resolver el alcance del usuario.", 403, "forbidden"),
            D(IdInvalid, "Validation", "idInstrumento", "El identificador del instrumento no es válido.", 400, "invalid_request"),
            D(NotFound, "NotFound", "idInstrumento", "El instrumento no existe.", 404, "not_found"),
            D(ListFailed, "Infrastructure", "instrumentos", "No fue posible consultar los instrumentos archivísticos.", 500, "error"),
            D(ReadFailed, "Infrastructure", "instrumento", "No fue posible consultar el instrumento archivístico.", 500, "error"),
            D(SeriesListFailed, "Infrastructure", "series", "No fue posible consultar las series del instrumento archivístico.", 500, "error"),
            D(SubSeriesListFailed, "Infrastructure", "subseries", "No fue posible consultar las subseries del instrumento archivístico.", 500, "error"),
            D(CyclesListFailed, "Infrastructure", "cycles", "No fue posible consultar los ciclos del instrumento archivístico.", 500, "error"),
            D(ContextUnresolved, "Security", "context", "No fue posible resolver el contexto del usuario.", 403, "forbidden"),
            D(SeriesIdInvalid, "Validation", "idSerie", "El identificador de la serie no es válido.", 400, "invalid_request"),
            D(SubSeriesIdInvalid, "Validation", "idSubSerie", "El identificador de la subserie no es válido.", 400, "invalid_request"),
            D(FechaBaseRequired, "Validation", "fechaBase", "La fecha base es obligatoria.", 400, "invalid_request"),
            D(FechaBaseInvalid, "Validation", "fechaBase", "La fecha base debe usar el formato yyyy-MM-dd.", 400, "invalid_request"),
            D(SeriesNotFound, "NotFound", "idSerie", "La serie no existe o no pertenece al instrumento.", 404, "not_found"),
            D(SubSeriesNotFound, "NotFound", "idSubSerie", "La subserie no existe o no pertenece a la serie.", 404, "not_found"),
            D(TypeUnsupported, "Business", "idTipoInstrumento", "El tipo de instrumento no admite cálculo de retención.", 422, "unprocessable"),
            D(RetentionReadFailed, "Infrastructure", "retencion", "No fue posible calcular la retención archivística.", 500, "error")
        }.ToDictionary(x => x.Code, StringComparer.Ordinal);

    public static InstrumentoArchivisticoErrorDescriptor Resolve(string? code) =>
        code is not null && Items.TryGetValue(code, out var descriptor) ? descriptor : Items[ReadFailed];

    private static InstrumentoArchivisticoErrorDescriptor D(
        string code, string type, string field, string userMessage, int httpStatus, string metaStatus) =>
        new(code, type, field, userMessage, httpStatus, metaStatus);
}

public sealed record InstrumentoArchivisticoErrorDescriptor(
    string Code, string Type, string Field, string UserMessage, int HttpStatus, string MetaStatus);

public static class InstrumentoArchivisticoErrorResponseFactory
{
    private static readonly Regex SensitiveContent = new(
        @"([A-Za-z]:\\[^\s\""']+|\bSELECT\b[\s\S]*|\b(password|token|authorization|connection\s*string)\b\s*[:=]\s*[^\s,;]+|\s+at\s+[\w\.<>\+]+\([^\)]*\))",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static AppResponses<T> Build<T>(string code, string? requestId, string? technicalDetail = null)
    {
        var descriptor = InstrumentoArchivisticoErrorCatalog.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        _ = Sanitize(technicalDetail);

        return new AppResponses<T>
        {
            success = false,
            message = descriptor.UserMessage,
            data = default!,
            meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = safeRequestId, Total = 0 },
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Field = descriptor.Field,
                    Message = descriptor.UserMessage,
                    UserMessage = descriptor.UserMessage
                }
            ]
        };
    }

    public static int ResolveHttpStatus(string? code) => InstrumentoArchivisticoErrorCatalog.Resolve(code).HttpStatus;

    public static string Sanitize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sanitized = SensitiveContent.Replace(value.Trim(), "[redacted]");
        return sanitized.Length <= 300 ? sanitized : sanitized[..300];
    }
}
