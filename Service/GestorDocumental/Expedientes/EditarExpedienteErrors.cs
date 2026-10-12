using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Expedientes;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Expedientes;

public sealed record EditarExpedienteErrorDescriptor(
    string Code, string Type, string Field, string UserMessage, int HttpStatus, string MetaStatus);

public static class EditarExpedienteErrorCatalog
{
    private static readonly IReadOnlyDictionary<string, EditarExpedienteErrorDescriptor> Items = new[]
    {
        D("EXPEDIENTE_EDIT_FORBIDDEN", "Security", "permission", "No tiene permiso para editar expedientes.", 403, "forbidden"),
        D("EXPEDIENTE_EDIT_SCOPE_FORBIDDEN", "Security", "scope", "El expediente no pertenece al alcance autorizado.", 403, "forbidden"),
        D("EXPEDIENTE_EDIT_NOT_FOUND", "NotFound", "idExpediente", "El expediente no existe.", 404, "not_found"),
        D("EXPEDIENTE_EDIT_AUTOREG_BLOCKED", "Business", "autoRegistro", "El expediente fue creado por auto registro y no puede editarse.", 409, "conflict"),
        D("EXPEDIENTE_EDIT_STATE_BLOCKED", "Business", "estadoExpediente", "El estado del expediente no permite edición.", 409, "conflict"),
        D("EXPEDIENTE_EDIT_OWNER_BLOCKED", "Business", "propietario", "El expediente pertenece a la producción documental de otro usuario.", 409, "conflict"),
        D("EXPEDIENTE_EDIT_CONCURRENCY", "Business", "rowVersion", "El expediente fue modificado por otro proceso. Recargue el formulario.", 409, "conflict"),
        D("EXPEDIENTE_EDIT_ROW_VERSION_REQUIRED", "Validation", "rowVersion", "La versión del expediente es obligatoria.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_ROW_VERSION_INVALID", "Validation", "rowVersion", "La versión del expediente no es válida.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_ORGANIZATION_INVALID", "Business", "idOrganigrama", "No fue posible resolver la estructura orgánica persistida del expediente.", 422, "unprocessable"),
        D("EXPEDIENTE_EDIT_CONTEXT_INVALID", "Security", "context", "No fue posible resolver el contexto autenticado.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_REQUEST_INVALID", "Validation", "request", "Los identificadores informados deben ser positivos.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_NAME_INVALID", "Validation", "nombreExpediente", "El nombre del expediente es obligatorio y admite máximo 120 caracteres.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_ALIAS_INVALID", "Validation", "aliasExpediente", "El alias admite máximo 120 caracteres.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_DATES_INVALID", "Validation", "fechaExtremaInicial", "Las fechas extremas no son válidas.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_FOLIOS_INVALID", "Validation", "numeroFolios", "El número de folios no puede ser negativo.", 400, "invalid_request"),
        D("EXPEDIENTE_EDIT_INSTRUMENT_NOT_FOUND", "NotFound", "idInstrumento", "El instrumento no existe o no está activo.", 404, "not_found"),
        D("EXPEDIENTE_EDIT_CLASSIFICATION_INVALID", "Business", "idSerie", "La serie o subserie no pertenece a la clasificación solicitada.", 422, "unprocessable"),
        D("EXPEDIENTE_EDIT_RETENTION_NOT_CONFIGURED", "Business", "retention", "La serie o subserie no registra el tiempo de retención obligatorio.", 422, "unprocessable"),
        D("EXPEDIENTE_EDIT_REFERENCE_INVALID", "Business", "reference", "Una referencia no existe, está inactiva o es incompatible.", 422, "unprocessable"),
        D("EXPEDIENTE_EDIT_RESPONSIBLE_INVALID", "Business", "idResponsable", "El responsable no existe, está inactivo o no puede resolverse de forma única.", 422, "unprocessable"),
        D("EXPEDIENTE_EDIT_FAILED", "Infrastructure", "edit", "No fue posible editar el expediente.", 500, "error")
    }.ToDictionary(x => x.Code, StringComparer.Ordinal);

    public static EditarExpedienteErrorDescriptor Resolve(string code) =>
        Items.TryGetValue(code, out var item) ? item : Items["EXPEDIENTE_EDIT_FAILED"];

    private static EditarExpedienteErrorDescriptor D(string code, string type, string field,
        string message, int status, string meta) => new(code, type, field, message, status, meta);
}

public static class EditarExpedienteErrorResponseFactory
{
    public static AppResponses<T> Build<T>(string code, string? requestId, string? userMessageOverride = null)
    {
        var descriptor = EditarExpedienteErrorCatalog.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        var message = string.IsNullOrWhiteSpace(userMessageOverride) ? descriptor.UserMessage : userMessageOverride;
        return new AppResponses<T>
        {
            success = false,
            message = descriptor.Code,
            data = default,
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Field = descriptor.Field,
                    Message = message,
                    UserMessage = message
                }
            ],
            meta = new AppMeta { Status = descriptor.MetaStatus, RequestId = safeRequestId }
        };
    }
}
