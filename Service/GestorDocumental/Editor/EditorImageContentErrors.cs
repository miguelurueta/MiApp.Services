using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.Editor;

public static class EditorImageContentErrorCatalog
{
    public const string UidInvalid = "GD_EDITOR_IMAGE_UID_INVALID";
    public const string ClaimInvalid = "GD_EDITOR_IMAGE_CLAIM_INVALID";
    public const string NotFound = "GD_EDITOR_IMAGE_NOT_FOUND";
    public const string StorageUnsupported = "GD_EDITOR_IMAGE_STORAGE_UNSUPPORTED";
    public const string ContentInvalid = "GD_EDITOR_IMAGE_CONTENT_INVALID";
    public const string ReadFailed = "GD_EDITOR_IMAGE_READ_FAILED";
}

public sealed record EditorImageContentErrorDescriptor(
    string Code,
    string Type,
    string Field,
    string UserMessage,
    int HttpStatus,
    string MetaStatus);

public static class EditorImageContentErrorDescriptors
{
    private static readonly IReadOnlyDictionary<string, EditorImageContentErrorDescriptor> Items =
        new[]
        {
            D(EditorImageContentErrorCatalog.UidInvalid, "Validation", "imageUid", "El identificador de imagen no es válido.", 400, "invalid_request"),
            D(EditorImageContentErrorCatalog.ClaimInvalid, "Security", "defaulalias", "No fue posible validar el contexto de empresa.", 400, "invalid_claim"),
            D(EditorImageContentErrorCatalog.NotFound, "NotFound", "imageUid", "No se encontró la imagen solicitada.", 404, "not_found"),
            D(EditorImageContentErrorCatalog.StorageUnsupported, "Conflict", "storageTypeCode", "El almacenamiento de la imagen no permite lectura directa.", 409, "unsupported_storage"),
            D(EditorImageContentErrorCatalog.ContentInvalid, "Integrity", "imageUid", "El contenido de la imagen no está disponible.", 500, "content_invalid"),
            D(EditorImageContentErrorCatalog.ReadFailed, "Infrastructure", "imageUid", "No fue posible recuperar la imagen.", 500, "read_failed")
        }.ToDictionary(item => item.Code, StringComparer.Ordinal);

    public static IReadOnlyCollection<EditorImageContentErrorDescriptor> All => Items.Values.ToArray();

    public static EditorImageContentErrorDescriptor Resolve(string? code) =>
        code is not null && Items.TryGetValue(code, out var descriptor)
            ? descriptor
            : Items[EditorImageContentErrorCatalog.ReadFailed];

    private static EditorImageContentErrorDescriptor D(
        string code,
        string type,
        string field,
        string userMessage,
        int httpStatus,
        string metaStatus) =>
        new(code, type, field, userMessage, httpStatus, metaStatus);
}

public static partial class EditorImageContentErrorResponseFactory
{
    private const int MaxTechnicalDetailLength = 256;

    public static AppResponses<T> Build<T>(string code, string? requestId)
    {
        var descriptor = EditorImageContentErrorDescriptors.Resolve(code);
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
                    Field = descriptor.Field,
                    Message = descriptor.UserMessage,
                    UserMessage = descriptor.UserMessage
                }
            ]
        };
    }

    public static int ResolveHttpStatus(string code) =>
        EditorImageContentErrorDescriptors.Resolve(code).HttpStatus;

    public static string EnsureRequestId(string? requestId) =>
        string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();

    public static string Sanitize(string? technicalDetail)
    {
        if (string.IsNullOrWhiteSpace(technicalDetail))
        {
            return string.Empty;
        }

        var value = technicalDetail.Trim();
        if (SensitiveTechnicalDetail().IsMatch(value))
        {
            return "[redacted]";
        }

        return value.Length <= MaxTechnicalDetailLength
            ? value
            : value[..MaxTechnicalDetailLength];
    }

    [GeneratedRegex(@"(?i)(select\s|insert\s|update\s|delete\s|from\s|where\s|authorization|bearer|token|password|secret|connection\s*string|defaultalias|stack\s*trace|[a-z]:\\|/home/|/var/)")]
    private static partial Regex SensitiveTechnicalDetail();
}

