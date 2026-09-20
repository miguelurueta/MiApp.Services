using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Services.Service.GestorDocumental.ContextoDocumental;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

public sealed record OperationalDocumentListExecutionResult(
    int HttpStatus,
    AppResponses<object> Response);

public interface IListaDocumentosRadicadosOperacionalService
{
    Task<OperationalDocumentListExecutionResult> QueryAsync(
        ListaDocumentosRadicadosTreeQueryRequestDto request,
        int usuarioId,
        string defaultDbAlias,
        string? defaultWorkflowDbAlias,
        string usuarioLogin,
        int? usuarioRadicadorId,
        string requestId,
        string ipAddress,
        CancellationToken cancellationToken = default);
}

public static class OperationalDocumentListErrorCatalog
{
    public const string InvalidRequest = "GD_OPERATIONAL_DOCUMENT_LIST_INVALID_REQUEST";
    public const string Forbidden = "GD_OPERATIONAL_DOCUMENT_LIST_FORBIDDEN";
    public const string ContextNotFound = "GD_OPERATIONAL_DOCUMENT_CONTEXT_NOT_FOUND";
    public const string ContextConflict = "GD_OPERATIONAL_DOCUMENT_CONTEXT_CONFLICT";
    public const string ScopeUnsupported = "GD_OPERATIONAL_DOCUMENT_SCOPE_UNSUPPORTED";
    public const string Unexpected = "GD_OPERATIONAL_DOCUMENT_LIST_UNEXPECTED";

    private static readonly IReadOnlyDictionary<string, OperationalDocumentListErrorDescriptor> Descriptors =
        new Dictionary<string, OperationalDocumentListErrorDescriptor>(StringComparer.Ordinal)
        {
            [InvalidRequest] = new(InvalidRequest, 400, "Validation", "request", "La solicitud operacional no es válida."),
            [Forbidden] = new(Forbidden, 403, "Security", "claims", "No tiene acceso a la consulta operacional solicitada."),
            [ContextNotFound] = new(ContextNotFound, 404, "NotFound", "context", "No se encontró el contexto documental solicitado."),
            [ContextConflict] = new(ContextConflict, 409, "Conflict", "context", "El contexto documental es ambiguo o inconsistente."),
            [ScopeUnsupported] = new(ScopeUnsupported, 422, "Business", "DocumentRelationScope", "El alcance documental solicitado no está soportado."),
            [Unexpected] = new(Unexpected, 500, "Infrastructure", "query", "No fue posible consultar la lista operacional de documentos.")
        };

    public static OperationalDocumentListErrorDescriptor Resolve(string code) =>
        Descriptors.TryGetValue(code, out var descriptor) ? descriptor : Descriptors[Unexpected];
}

public sealed record OperationalDocumentListErrorDescriptor(
    string Code, int HttpStatus, string Type, string Field, string UserMessage);

public static class OperationalDocumentListErrorResponseFactory
{
    public static OperationalDocumentListExecutionResult Create(
        string code, string requestId, string? field = null, string? userMessage = null)
    {
        var descriptor = OperationalDocumentListErrorCatalog.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? "unavailable" : requestId.Trim();
        var safeMessage = string.IsNullOrWhiteSpace(userMessage) ? descriptor.UserMessage : userMessage.Trim();
        return new(descriptor.HttpStatus, new AppResponses<object>
        {
            success = false,
            message = safeMessage,
            data = null!,
            meta = new AppMeta
            {
                Status = descriptor.HttpStatus >= 500 ? "error" : "rejected",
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
                    Field = string.IsNullOrWhiteSpace(field) ? descriptor.Field : field.Trim(),
                    Message = safeMessage,
                    UserMessage = safeMessage
                }
            ]
        });
    }
}

public sealed class ListaDocumentosRadicadosOperacionalService(
    IListaDocumentosRadicadosRepository repository,
    IContextoDocumentalRadicadoService contextService,
    IStorageDeleteRestrictionPipeline deleteRestrictionPipeline,
    ILogger<ListaDocumentosRadicadosOperacionalService> logger)
    : IListaDocumentosRadicadosOperacionalService
{
    public async Task<OperationalDocumentListExecutionResult> QueryAsync(
        ListaDocumentosRadicadosTreeQueryRequestDto request,
        int usuarioId,
        string defaultDbAlias,
        string? defaultWorkflowDbAlias,
        string usuarioLogin,
        int? usuarioRadicadorId,
        string requestId,
        string ipAddress,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        try
        {
            var validation = ValidateAndNormalize(
                request, usuarioId, defaultDbAlias, usuarioLogin, safeRequestId);
            if (validation is not null) return validation;

            if (!DeleteSourceModuleCatalog.TryNormalizePublicSource(request.SourceModule, out var publicSourceModule))
                return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                    "SourceModule", "El módulo operacional no es válido.", safeRequestId);

            if (string.Equals(request.ResolutionSource, "WORKFLOW", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(publicSourceModule, DeleteSourceModuleCatalog.Workflow, StringComparison.Ordinal))
                return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                    "SourceModule", "El módulo no corresponde al contexto Workflow.", safeRequestId);
            if (string.Equals(request.ResolutionSource, "RADICACION", StringComparison.OrdinalIgnoreCase))
            {
                var isRadicacionSource = string.Equals(
                    publicSourceModule, DeleteSourceModuleCatalog.Radicacion, StringComparison.Ordinal);
                var isLegacyProduccionSource = string.Equals(
                    publicSourceModule, DeleteSourceModuleCatalog.Produccion, StringComparison.Ordinal);
                if (!isRadicacionSource && !isLegacyProduccionSource)
                    return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                        "SourceModule", "El módulo no corresponde al contexto de Radicación.", safeRequestId);

                // PRODUCCION se admite únicamente como entrada transitoria; el
                // contrato público queda normalizado a RADICACION.
                publicSourceModule = DeleteSourceModuleCatalog.Radicacion;
            }

            if (!DeleteSourceModuleCatalog.TryNormalize(publicSourceModule, out var effectivePolicySourceModule))
                return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                    "SourceModule", "El módulo operacional no tiene política efectiva.", safeRequestId);

            var suppliedCabinet = request.NombreGabinete?.Trim();
            var suppliedField = request.CampoRadicado?.Trim();
            var contextResult = await contextService.ResolveAsync(new ContextoDocumentalRequest(
                request.Radicado, null, request.ResolutionSource, request.Tipo,
                request.IdRutaWorkflow, request.IdTareaWorkflow, usuarioId, defaultDbAlias.Trim(),
                defaultWorkflowDbAlias, safeRequestId, usuarioLogin.Trim(), usuarioRadicadorId,
                request.WorkflowAccessMode), cancellationToken).ConfigureAwait(false);

            if (!contextResult.Success || contextResult.Data is null)
                return MapContextError(contextResult, safeRequestId);

            if ((!string.IsNullOrWhiteSpace(suppliedCabinet) &&
                 !string.Equals(suppliedCabinet, contextResult.Data.NombreGabinete, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(suppliedField) &&
                 !ContextoDocumentalPolicyCatalog.IsDocumentRelationField(suppliedField)))
                return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                    "context", "El contexto recibido no coincide con el contexto canónico.", safeRequestId);

            request.NombreGabinete = contextResult.Data.NombreGabinete;
            request.CampoRadicado = ContextoDocumentalPolicyCatalog.DocumentRelationField;
            request.SourceModule = publicSourceModule;
            request.DocumentRelationScope = ContextoDocumentalPolicyCatalog.DocumentsOnlyScope;

            var repositoryResult = await repository.SolicitaDocumentosRelacionadosAsync(request, defaultDbAlias.Trim())
                .ConfigureAwait(false);
            if (!repositoryResult.success)
                return Error(500, OperationalDocumentListErrorCatalog.Unexpected,
                    "repository", "No fue posible consultar los documentos.", safeRequestId);

            var sourceRows = repositoryResult.data?.Rows ?? [];
            var capabilities = new Dictionary<long, bool>();
            foreach (var row in sourceRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var restriction = await deleteRestrictionPipeline.EvaluateAsync(new StorageDeleteRestrictionContext
                {
                    IdAlmacen = row.ID,
                    NombreGabinete = request.NombreGabinete,
                    SourceModule = effectivePolicySourceModule,
                    UsuarioId = usuarioId,
                    DefaultDbAlias = defaultDbAlias.Trim(),
                    WorkflowDbAlias = defaultWorkflowDbAlias?.Trim() ?? string.Empty,
                    RequestId = safeRequestId,
                    IpAddress = ipAddress?.Trim() ?? string.Empty,
                    UsuarioLogin = usuarioLogin.Trim().ToUpperInvariant()
                }, cancellationToken).ConfigureAwait(false);
                capabilities[row.ID] = restriction.CanDelete;
            }

            var rows = ListaDocumentosRadicadoService.MapRows(
                sourceRows, request.ViewMode, request.NombreGabinete, publicSourceModule, capabilities,
                includeSourceModuleWhenDenied: string.Equals(
                    publicSourceModule, DeleteSourceModuleCatalog.Radicacion, StringComparison.Ordinal));
            var total = Math.Max(repositoryResult.data?.TotalRecords ?? 0, rows.Count);
            object payload = request.IncludeConfig
                ? ListaDocumentosRadicadoService.BuildTable(request, rows, total,
                    capabilities.Values.Any(x => x), addActionsAvailable: false)
                : new DynamicUiRowsOnlyDto
                {
                    TableId = string.IsNullOrWhiteSpace(request.TableId)
                        ? "InboxListaDocumentosRadicado"
                        : request.TableId,
                    Rows = rows,
                    Pagination = request.EnablePagination ?? true
                        ? new PaginationDto { Page = request.Page, PageSize = request.PageSize, Total = total }
                        : null
                };

            logger.LogInformation(
                "Operational document list completed requestId={RequestId} usuarioId={UsuarioId} resolutionSource={ResolutionSource} publicSourceModule={PublicSourceModule} effectivePolicySourceModule={EffectivePolicySourceModule} rowCount={RowCount} deletableRows={DeletableRows} durationMs={DurationMs}",
                safeRequestId, usuarioId, request.ResolutionSource, publicSourceModule, effectivePolicySourceModule, rows.Count,
                capabilities.Count(x => x.Value), stopwatch.ElapsedMilliseconds);

            return new OperationalDocumentListExecutionResult(200, new AppResponses<object>
            {
                success = true,
                message = rows.Count == 0 ? "Sin resultados" : "OK",
                data = payload,
                meta = new AppMeta
                {
                    Status = "success",
                    RequestId = safeRequestId,
                    ResponseVersion = "1.0",
                    Total = total,
                    Page = request.Page,
                    PageSize = request.PageSize
                },
                errors = []
            });
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            logger.LogError(exception,
                "Operational document list failed requestId={RequestId} usuarioId={UsuarioId} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode}",
                safeRequestId, usuarioId, "query", stopwatch.ElapsedMilliseconds,
                OperationalDocumentListErrorCatalog.Unexpected);
            return Error(500, OperationalDocumentListErrorCatalog.Unexpected,
                "query", "No fue posible consultar la lista operacional de documentos.", safeRequestId);
        }
    }

    private static OperationalDocumentListExecutionResult? ValidateAndNormalize(
        ListaDocumentosRadicadosTreeQueryRequestDto? request,
        int usuarioId,
        string defaultDbAlias,
        string usuarioLogin,
        string requestId)
    {
        if (request is null || usuarioId <= 0 || string.IsNullOrWhiteSpace(defaultDbAlias) ||
            string.IsNullOrWhiteSpace(usuarioLogin))
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "request", "La solicitud o identidad autenticada no es válida.", requestId);

        request.Radicado = request.Radicado?.Trim() ?? string.Empty;
        request.ResolutionSource = request.ResolutionSource?.Trim().ToUpperInvariant() ?? string.Empty;
        request.SourceModule = request.SourceModule?.Trim() ?? string.Empty;
        request.DocumentRelationScope = string.IsNullOrWhiteSpace(request.DocumentRelationScope)
            ? ContextoDocumentalPolicyCatalog.DocumentsOnlyScope
            : request.DocumentRelationScope.Trim();
        request.ViewMode = request.ViewMode?.Trim() ?? string.Empty;
        request.TableId = request.TableId?.Trim() ?? string.Empty;
        request.Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? null : request.Tipo.Trim();
        request.WorkflowAccessMode = string.IsNullOrWhiteSpace(request.WorkflowAccessMode)
            ? null
            : request.WorkflowAccessMode.Trim().ToUpperInvariant();

        if (string.IsNullOrWhiteSpace(request.Radicado) || request.Page <= 0 || request.PageSize <= 0 ||
            request.StructuredFilters is null ||
            (!string.Equals(request.ViewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(request.ViewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)) ||
            (!string.Equals(request.ResolutionSource, "RADICACION", StringComparison.Ordinal) &&
             !string.Equals(request.ResolutionSource, "WORKFLOW", StringComparison.Ordinal)))
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "request", "La solicitud operacional contiene valores inválidos.", requestId);

        if (string.Equals(request.ResolutionSource, "RADICACION", StringComparison.Ordinal) &&
            request.WorkflowAccessMode is not null)
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "WorkflowAccessMode", "WorkflowAccessMode no aplica para RADICACION.", requestId);

        if (string.Equals(request.ResolutionSource, "WORKFLOW", StringComparison.Ordinal))
        {
            request.WorkflowAccessMode ??= WorkflowDocumentAccessModeCatalog.GestionRespuesta;
            if (!WorkflowDocumentAccessModeCatalog.IsSupported(request.WorkflowAccessMode))
                return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                    "WorkflowAccessMode", "WorkflowAccessMode no es válido.", requestId);
        }

        if (!string.Equals(request.DocumentRelationScope,
                ContextoDocumentalPolicyCatalog.DocumentsOnlyScope, StringComparison.OrdinalIgnoreCase))
            return Error(422, OperationalDocumentListErrorCatalog.ScopeUnsupported,
                "DocumentRelationScope", "El alcance documental solicitado no está soportado.", requestId);

        return null;
    }

    private static OperationalDocumentListExecutionResult MapContextError(
        ContextoDocumentalServiceResult result,
        string requestId) => result.HttpStatus switch
        {
            403 => Error(403, OperationalDocumentListErrorCatalog.Forbidden,
                "context", "No tiene acceso al contexto documental solicitado.", requestId),
            404 => Error(404, OperationalDocumentListErrorCatalog.ContextNotFound,
                "context", "No se encontró el contexto documental solicitado.", requestId),
            409 => Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                "context", "El contexto documental es ambiguo o inconsistente.", requestId),
            _ => Error(result.HttpStatus >= 500 ? 500 : 400,
                result.HttpStatus >= 500 ? OperationalDocumentListErrorCatalog.Unexpected : OperationalDocumentListErrorCatalog.InvalidRequest,
                "context", "No fue posible resolver un contexto documental válido.", requestId)
        };

    private static OperationalDocumentListExecutionResult Error(
        int httpStatus, string code, string field, string userMessage, string requestId)
    {
        var result = OperationalDocumentListErrorResponseFactory.Create(code, requestId, field, userMessage);
        return result.HttpStatus == httpStatus ? result : result with { HttpStatus = httpStatus };
    }
}
