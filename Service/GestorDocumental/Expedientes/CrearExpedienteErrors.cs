using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public sealed record CrearExpedienteErrorDescriptor(
    string Code, string Type, string Field, string UserMessage, int HttpStatus, string MetaStatus);

public static class CrearExpedienteErrorCatalog
{
    private static readonly IReadOnlyDictionary<string, CrearExpedienteErrorDescriptor> Items = new[]
    {
        D("EXPEDIENTE_CREATE_FORBIDDEN", "Security", "permission", "No tiene permiso para registrar expedientes.", 403, "forbidden"),
        D("EXPEDIENTE_SCOPE_FORBIDDEN", "Security", "scope", "El organigrama o área no pertenece al alcance autorizado.", 403, "forbidden"),
        D("EXPEDIENTE_CONTEXT_INVALID", "Security", "context", "No fue posible resolver el contexto autenticado.", 400, "invalid_request"),
        D("EXPEDIENTE_NAME_INVALID", "Validation", "nombreExpediente", "El nombre del expediente es obligatorio y admite máximo 120 caracteres.", 400, "invalid_request"),
        D("EXPEDIENTE_ALIAS_INVALID", "Validation", "aliasExpediente", "El alias admite máximo 120 caracteres.", 400, "invalid_request"),
        D("EXPEDIENTE_REQUEST_INVALID", "Validation", "request", "Los identificadores informados deben ser positivos.", 400, "invalid_request"),
        D("EXPEDIENTE_DATES_INVALID", "Validation", "fechaExtremaInicial", "Las fechas extremas no son válidas.", 400, "invalid_request"),
        D("EXPEDIENTE_FOLIOS_INVALID", "Validation", "numeroFolios", "El número de folios no puede ser negativo.", 400, "invalid_request"),
        D("EXPEDIENTE_INSTRUMENT_NOT_FOUND", "NotFound", "idInstrumento", "El instrumento no existe o no está activo.", 404, "not_found"),
        D("EXPEDIENTE_CLASSIFICATION_INVALID", "Business", "idSerie", "La serie o subserie no pertenece a la clasificación solicitada.", 422, "unprocessable"),
        D("EXPEDIENTE_RETENTION_NOT_CONFIGURED", "Business", "retention", "La serie o subserie no registra el tiempo de retención obligatorio.", 422, "unprocessable"),
        D("EXPEDIENTE_REFERENCE_INVALID", "Business", "reference", "Una referencia no existe, está inactiva o es incompatible.", 422, "unprocessable"),
        D("EXPEDIENTE_CREATE_FAILED", "Infrastructure", "create", "No fue posible crear el expediente.", 500, "error")
    }.ToDictionary(x => x.Code, StringComparer.Ordinal);

    public static CrearExpedienteErrorDescriptor Resolve(string code) =>
        Items.TryGetValue(code, out var item) ? item : Items["EXPEDIENTE_CREATE_FAILED"];

    private static CrearExpedienteErrorDescriptor D(string code, string type, string field,
        string message, int status, string meta) => new(code, type, field, message, status, meta);
}

public static class CrearExpedienteErrorResponseFactory
{
    public static AppResponses<CrearExpedienteResponseDto> Build(string code, string? requestId,
        string? userMessageOverride = null, CrearExpedienteDiagnostic? diagnostic = null)
    {
        var descriptor = CrearExpedienteErrorCatalog.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        var message = string.IsNullOrWhiteSpace(userMessageOverride) ? descriptor.UserMessage : userMessageOverride;
        return new AppResponses<CrearExpedienteResponseDto>
        {
            success = false,
            message = descriptor.Code,
            data = null,
            errors = [new AppError { Type = descriptor.Type, Code = descriptor.Code,
                Field = descriptor.Field, Message = message, UserMessage = message }],
            meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = safeRequestId,
                Metadata = descriptor.Type == "Infrastructure" ? diagnostic?.ToMetadata() : null }
        };
    }
}
