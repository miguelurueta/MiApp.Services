using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.ContextoDocumental;
using MiApp.DTOs.DTOs.Utilidades;

namespace MiApp.Services.Service.GestorDocumental.ContextoDocumental;

public sealed record ContextoDocumentalErrorDescriptor(
    string Code, string Type, string Field, string UserMessage, int HttpStatus, string MetaStatus);

public static class ContextoDocumentalErrorDescriptors
{
    private static readonly IReadOnlyDictionary<string, ContextoDocumentalErrorDescriptor> Items =
        new[]
        {
            D(ContextoDocumentalErrorCatalog.InvalidRequest, "Validation", "request", "La solicitud de contexto documental no es válida.", 400, "invalid_request"),
            D(ContextoDocumentalErrorCatalog.SourceInvalid, "Validation", "resolutionSource", "La fuente de resolución indicada no es válida.", 400, "source_invalid"),
            D(ContextoDocumentalErrorCatalog.NotFound, "NotFound", "radicado", "No se encontró el contexto documental solicitado.", 404, "not_found"),
            D(ContextoDocumentalErrorCatalog.Forbidden, "Security", "radicado", "No tiene acceso al contexto documental solicitado.", 403, "forbidden"),
            D(ContextoDocumentalErrorCatalog.Ambiguous, "Conflict", "radicado", "El contexto documental presenta información conflictiva.", 409, "ambiguous"),
            D(ContextoDocumentalErrorCatalog.WorkflowMismatch, "Conflict", "radicado", "Los datos de Workflow no corresponden al contexto solicitado.", 409, "workflow_mismatch"),
            D(ContextoDocumentalErrorCatalog.ConfigurationInvalid, "Configuration", "configuration", "No fue posible resolver la configuración documental.", 500, "configuration_invalid"),
            D(ContextoDocumentalErrorCatalog.Unexpected, "Infrastructure", "contextoDocumental", "Ocurrió un error inesperado al resolver el contexto documental.", 500, "error")
        }.ToDictionary(x => x.Code, StringComparer.Ordinal);

    public static ContextoDocumentalErrorDescriptor Resolve(string? code) =>
        code is not null && Items.TryGetValue(code, out var descriptor)
            ? descriptor
            : Items[ContextoDocumentalErrorCatalog.Unexpected];

    private static ContextoDocumentalErrorDescriptor D(
        string code, string type, string field, string message, int status, string metaStatus) =>
        new(code, type, field, message, status, metaStatus);
}

public static class ContextoDocumentalErrorResponseFactory
{
    public static AppResponses<ContextoDocumentalRadicadoDto?> Build(string code, string? requestId)
    {
        var descriptor = ContextoDocumentalErrorDescriptors.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        return new AppResponses<ContextoDocumentalRadicadoDto?>
        {
            success = false,
            message = descriptor.UserMessage,
            data = null,
            meta = new AppMeta
            {
                Status = descriptor.MetaStatus,
                RequestId = safeRequestId,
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

    public static int ResolveHttpStatus(string code) => ContextoDocumentalErrorDescriptors.Resolve(code).HttpStatus;
}
