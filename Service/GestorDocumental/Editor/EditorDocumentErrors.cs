using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Editor;

public static class EditorDocumentErrorCatalog
{
    public const string AliasInvalid = "GD_EDITOR_ALIAS_INVALID";
    public const string ActorInvalid = "GD_EDITOR_ACTOR_INVALID";
    public const string RequestInvalid = "GD_EDITOR_REQUEST_INVALID";
    public const string TemplatePairInvalid = "GD_EDITOR_TEMPLATE_PAIR_INVALID";
    public const string TemplateResolutionInvalid = "GD_EDITOR_TEMPLATE_RESOLUTION_INVALID";
    public const string TemplateChangeForbidden = "GD_EDITOR_TEMPLATE_CHANGE_FORBIDDEN";
    public const string ContextNotFound = "GD_EDITOR_CONTEXT_NOT_FOUND";
    public const string DocumentNotFound = "GD_EDITOR_DOCUMENT_NOT_FOUND";
    public const string DocumentContextMismatch = "GD_EDITOR_DOCUMENT_CONTEXT_MISMATCH";
    public const string MultipleDocuments = "GD_EDITOR_MULTIPLE_DOCUMENTS";
    public const string SaveFailed = "GD_EDITOR_SAVE_FAILED";
    public const string ContextSaveFailed = "GD_EDITOR_CONTEXT_SAVE_FAILED";
    public const string ImageSyncFailed = "GD_EDITOR_IMAGE_SYNC_FAILED";
    public const string Unexpected = "GD_EDITOR_UNEXPECTED";
}

public sealed record EditorDocumentErrorDescriptor(
    string Code,
    string Type,
    string Field,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

public static class EditorDocumentErrorDescriptors
{
    private static readonly IReadOnlyDictionary<string, EditorDocumentErrorDescriptor> Items =
        new[]
        {
            D(EditorDocumentErrorCatalog.AliasInvalid, "Security", "defaulalias", "No fue posible validar el contexto de empresa.", 401, "unauthorized"),
            D(EditorDocumentErrorCatalog.ActorInvalid, "Security", "usuarioid", "No fue posible validar la identidad del usuario.", 401, "unauthorized"),
            D(EditorDocumentErrorCatalog.RequestInvalid, "Validation", "request", "La solicitud contiene datos inválidos.", 400, "invalid_request"),
            D(EditorDocumentErrorCatalog.TemplatePairInvalid, "Validation", "templateId", "La plantilla y su versión deben informarse juntas y con valores positivos.", 400, "invalid_template"),
            D(EditorDocumentErrorCatalog.TemplateResolutionInvalid, "Conflict", "templateDefinitionId", "No fue posible resolver de forma coherente la plantilla del documento.", 409, "template_conflict"),
            D(EditorDocumentErrorCatalog.TemplateChangeForbidden, "Conflict", "templateId", "No está permitido cambiar la plantilla de un documento existente.", 409, "template_conflict"),
            D(EditorDocumentErrorCatalog.ContextNotFound, "NotFound", "contextCode", "No se encontró un contexto de editor activo.", 404, "not_found"),
            D(EditorDocumentErrorCatalog.DocumentNotFound, "NotFound", "documentId", "No se encontró el documento solicitado.", 404, "not_found"),
            D(EditorDocumentErrorCatalog.DocumentContextMismatch, "Security", "documentId", "El documento no corresponde al contexto indicado.", 409, "context_conflict"),
            D(EditorDocumentErrorCatalog.MultipleDocuments, "Conflict", "contextCode", "Existen múltiples documentos activos para el contexto.", 409, "context_conflict"),
            D(EditorDocumentErrorCatalog.SaveFailed, "Infrastructure", "document", "No fue posible guardar el documento.", 500, "save_failed"),
            D(EditorDocumentErrorCatalog.ContextSaveFailed, "Infrastructure", "context", "No fue posible guardar el contexto del documento.", 500, "context_save_failed"),
            D(EditorDocumentErrorCatalog.ImageSyncFailed, "Infrastructure", "imageUids", "No fue posible sincronizar las imágenes del documento.", 500, "image_sync_failed"),
            D(EditorDocumentErrorCatalog.Unexpected, "Infrastructure", "system", "No fue posible completar la operación del editor.", 500, "unexpected_error")
        }.ToDictionary(item => item.Code, StringComparer.Ordinal);

    public static EditorDocumentErrorDescriptor Resolve(string? code) =>
        code is not null && Items.TryGetValue(code, out var descriptor)
            ? descriptor
            : Items[EditorDocumentErrorCatalog.Unexpected];

    private static EditorDocumentErrorDescriptor D(
        string code,
        string type,
        string field,
        string userMessage,
        int httpStatus,
        string metaStatus) =>
        new(code, type, field, userMessage, httpStatus, metaStatus);
}

public static class EditorDocumentErrorResponseFactory
{
    public static AppResponses<T> Build<T>(string code, string? requestId, string? field = null)
    {
        var descriptor = EditorDocumentErrorDescriptors.Resolve(code);
        return new AppResponses<T>
        {
            success = false,
            message = descriptor.UserMessage,
            data = default!,
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus,
                RequestId = EnsureRequestId(requestId),
                ResponseVersion = "1.0",
                Total = 0
            },
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Field = field ?? descriptor.Field,
                    Message = descriptor.UserMessage,
                    UserMessage = descriptor.UserMessage
                }
            ]
        };
    }

    public static int ResolveHttpStatus<T>(AppResponses<T>? response)
    {
        var code = response?.errors?.OfType<AppError>().FirstOrDefault()?.Code;
        return EditorDocumentErrorDescriptors.Resolve(code).HttpStatus;
    }

    public static string EnsureRequestId(string? requestId) =>
        string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
}
