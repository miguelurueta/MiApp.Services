using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System.Data;

namespace MiApp.Services.Service.GestorDocumental.Editor;

public interface IServiceFullSaveEditorDocument
{
    Task<AppResponses<RaEditorDocument?>> FullSaveAsync(
        FullSaveEditorDocumentRequestDto request,
        string defaultDbAlias,
        string actor,
        string? requestId = null,
        CancellationToken cancellationToken = default);
}

public sealed class ServiceFullSaveEditorDocument : IServiceFullSaveEditorDocument
{
    private readonly IGuardaEditorDocumentRepository _guardaRepo;
    private readonly ISolicitaEditorDocumentByIdRepository _documentByIdRepo;
    private readonly ISolicitaEditorContextDefinitionRepository _catalogRepo;
    private readonly IGuardaEditorDocumentContextRepository _contextRepo;
    private readonly ISincronizaEditorDocumentImagesRepository _sincronizaRepo;
    private readonly IDbConnectionFactory _dbConnectionFactory;
    private readonly ILogger<ServiceFullSaveEditorDocument>? _logger;

    public ServiceFullSaveEditorDocument(
        IGuardaEditorDocumentRepository guardaRepo,
        ISolicitaEditorContextDefinitionRepository catalogRepo,
        IGuardaEditorDocumentContextRepository contextRepo,
        ISincronizaEditorDocumentImagesRepository sincronizaRepo,
        IDbConnectionFactory dbConnectionFactory,
        ISolicitaEditorDocumentByIdRepository documentByIdRepo,
        ILogger<ServiceFullSaveEditorDocument>? logger = null)
    {
        _guardaRepo = guardaRepo;
        _catalogRepo = catalogRepo;
        _contextRepo = contextRepo;
        _sincronizaRepo = sincronizaRepo;
        _dbConnectionFactory = dbConnectionFactory;
        _documentByIdRepo = documentByIdRepo;
        _logger = logger;
    }

    public async Task<AppResponses<RaEditorDocument?>> FullSaveAsync(
        FullSaveEditorDocumentRequestDto request,
        string defaultDbAlias,
        string actor,
        string? requestId = null,
        CancellationToken cancellationToken = default)
    {
        var effectiveRequestId = EditorDocumentErrorResponseFactory.EnsureRequestId(requestId);
        if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Failure(EditorDocumentErrorCatalog.AliasInvalid, effectiveRequestId);
        if (string.IsNullOrWhiteSpace(actor)) return Failure(EditorDocumentErrorCatalog.ActorInvalid, effectiveRequestId);
        if (request == null) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "request");
        if (string.IsNullOrWhiteSpace(request.DocumentHtml)) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "documentHtml");
        if (string.IsNullOrWhiteSpace(request.ContextCode)) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "contextCode");
        if (request.EntityId <= 0) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "entityId");
        if (request.ImageUids == null) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "imageUids");
        if (!IsValidTemplatePair(request.TemplateId, request.TemplateVersion))
            return Failure(EditorDocumentErrorCatalog.TemplatePairInvalid, effectiveRequestId);

        IDbConnection? conn = null;
        IDbTransaction? trans = null;
        var stage = "Validate";
        var alias = defaultDbAlias.Trim();
        var normalizedActor = actor.Trim();
        var contextCode = NormalizeContextCode(request.ContextCode);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            conn = await _dbConnectionFactory.GetOpenConnectionAsync(alias);
            trans = conn.BeginTransaction();

            stage = "ResolveContext";
            var definitionResult = await _catalogRepo.SolicitaPorContextCodeAsync(contextCode, alias, conn, trans);
            if (definitionResult?.success != true || definitionResult.data == null)
                return Rollback(trans, Failure(EditorDocumentErrorCatalog.ContextNotFound, effectiveRequestId));

            var definition = definitionResult.data;
            var templateId = request.TemplateId;
            var templateVersion = request.TemplateVersion;
            var createdBy = normalizedActor;

            if (request.DocumentId.GetValueOrDefault() > 0)
            {
                stage = "LoadExisting";
                cancellationToken.ThrowIfCancellationRequested();
                var existingResult = await _documentByIdRepo.SolicitaByIdAsync(request.DocumentId!.Value, alias, conn, trans);
                if (existingResult?.success != true || existingResult.data == null)
                    return Rollback(trans, Failure(EditorDocumentErrorCatalog.DocumentNotFound, effectiveRequestId));

                var existing = existingResult.data;
                var activeContext = await _contextRepo.TryGetActiveByEntityAsync(
                    definition.ContextDefinitionId,
                    request.EntityId,
                    alias,
                    conn,
                    trans);

                if (activeContext?.success != true ||
                    activeContext.data == null ||
                    activeContext.data.DocumentId != existing.DocumentId)
                    return Rollback(trans, Failure(EditorDocumentErrorCatalog.DocumentContextMismatch, effectiveRequestId));

                if (!IsValidTemplatePair(existing.TemplateId, existing.TemplateVersion))
                    return Rollback(trans, Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId));

                if (templateId.HasValue &&
                    (templateId != existing.TemplateId || templateVersion != existing.TemplateVersion))
                    return Rollback(trans, Failure(EditorDocumentErrorCatalog.TemplateChangeForbidden, effectiveRequestId));

                templateId = existing.TemplateId;
                templateVersion = existing.TemplateVersion;
                createdBy = string.IsNullOrWhiteSpace(existing.CreatedBy) ? normalizedActor : existing.CreatedBy;
            }

            stage = "SaveDocument";
            cancellationToken.ThrowIfCancellationRequested();
            var saveResult = await _guardaRepo.GuardaEditorDocumentAsync(
                new GuardaEditorDocumentRequestDto
                {
                    DocumentId = request.DocumentId,
                    TemplateId = templateId,
                    TemplateVersion = templateVersion,
                    DocumentTitle = request.DocumentTitle,
                    DocumentHtml = request.DocumentHtml,
                    StatusCode = request.StatusCode,
                    CreatedBy = createdBy,
                    UpdatedBy = normalizedActor
                },
                alias,
                conn,
                trans);

            if (saveResult?.success != true || saveResult.data == null || saveResult.data.DocumentId <= 0)
                return Rollback(trans, Failure(EditorDocumentErrorCatalog.SaveFailed, effectiveRequestId));

            var documentId = saveResult.data.DocumentId;
            stage = "SaveContext";
            var contextValidation = await ValidateContextAsync(
                definition.ContextDefinitionId,
                definition.RequiresUniqueEntity,
                definition.AllowMultipleDocuments,
                definition.AllowMultipleContextsPerDocument,
                documentId,
                request.EntityId,
                alias,
                conn,
                trans,
                effectiveRequestId);
            if (contextValidation != null)
                return Rollback(trans, contextValidation);

            var contextResult = await _contextRepo.GuardaEditorDocumentContextAsync(
                documentId,
                definition.ContextDefinitionId,
                request.EntityId,
                normalizedActor,
                alias,
                conn,
                trans);
            if (contextResult?.success != true || contextResult.data == null)
                return Rollback(trans, Failure(EditorDocumentErrorCatalog.ContextSaveFailed, effectiveRequestId));

            stage = "SyncImages";
            cancellationToken.ThrowIfCancellationRequested();
            var imageResult = await _sincronizaRepo.SincronizaAsync(
                documentId,
                NormalizeImageUids(request.ImageUids),
                alias,
                conn,
                trans);
            if (imageResult?.success != true)
                return Rollback(trans, Failure(EditorDocumentErrorCatalog.ImageSyncFailed, effectiveRequestId));

            stage = "Commit";
            trans.Commit();
            _logger?.LogInformation(
                "editor.full-save.completed requestId={RequestId} usuarioId={UsuarioId} stage={Stage} documentId={DocumentId} contextCode={ContextCode} entityId={EntityId}",
                effectiveRequestId,
                normalizedActor,
                stage,
                documentId,
                contextCode,
                request.EntityId);

            saveResult.meta = new AppMeta { Status = "ok", RequestId = effectiveRequestId, ResponseVersion = "1.0", Total = 1 };
            return saveResult;
        }
        catch (OperationCanceledException)
        {
            try { trans?.Rollback(); } catch { }
            throw;
        }
        catch (Exception ex)
        {
            try { trans?.Rollback(); } catch { }
            _logger?.LogError(
                "editor.full-save.failed requestId={RequestId} usuarioId={UsuarioId} stage={Stage} errorCode={ErrorCode} exceptionType={ExceptionType} contextCode={ContextCode} entityId={EntityId}",
                effectiveRequestId,
                normalizedActor,
                stage,
                EditorDocumentErrorCatalog.Unexpected,
                ex.GetType().Name,
                contextCode,
                request.EntityId);
            return Failure(EditorDocumentErrorCatalog.Unexpected, effectiveRequestId);
        }
        finally
        {
            trans?.Dispose();
            conn?.Dispose();
        }
    }

    private async Task<AppResponses<RaEditorDocument?>?> ValidateContextAsync(
        long contextDefinitionId,
        bool requiresUniqueEntity,
        bool allowMultipleDocuments,
        bool allowMultipleContextsPerDocument,
        long documentId,
        long entityId,
        string alias,
        IDbConnection conn,
        IDbTransaction trans,
        string requestId)
    {
        if (requiresUniqueEntity || !allowMultipleDocuments)
        {
            var activeByEntity = await _contextRepo.TryGetActiveByEntityAsync(contextDefinitionId, entityId, alias, conn, trans);
            if (activeByEntity?.success != true)
                return Failure(EditorDocumentErrorCatalog.ContextSaveFailed, requestId);
            if (activeByEntity.data != null && activeByEntity.data.DocumentId != documentId)
                return Failure(EditorDocumentErrorCatalog.DocumentContextMismatch, requestId, "entityId");
        }

        if (!allowMultipleContextsPerDocument)
        {
            var activeByDocument = await _contextRepo.TryGetActiveByDocumentAndDefinitionAsync(documentId, contextDefinitionId, alias, conn, trans);
            if (activeByDocument?.success != true)
                return Failure(EditorDocumentErrorCatalog.ContextSaveFailed, requestId);
            if (activeByDocument.data != null && activeByDocument.data.EntityId != entityId)
                return Failure(EditorDocumentErrorCatalog.DocumentContextMismatch, requestId);
        }

        return null;
    }

    private static bool IsValidTemplatePair(long? templateId, int? templateVersion) =>
        (!templateId.HasValue && !templateVersion.HasValue) ||
        (templateId.GetValueOrDefault() > 0 && templateVersion.GetValueOrDefault() > 0);

    private static string NormalizeContextCode(string contextCode) =>
        contextCode.Trim().ToUpperInvariant();

    private static IReadOnlyCollection<string> NormalizeImageUids(IEnumerable<string> imageUids) =>
        imageUids
            .Where(uid => !string.IsNullOrWhiteSpace(uid))
            .Select(uid => uid.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private static AppResponses<RaEditorDocument?> Failure(string code, string requestId, string? field = null) =>
        EditorDocumentErrorResponseFactory.Build<RaEditorDocument?>(code, requestId, field);

    private static AppResponses<RaEditorDocument?> Rollback(
        IDbTransaction transaction,
        AppResponses<RaEditorDocument?> response)
    {
        try { transaction.Rollback(); } catch { }
        return response;
    }
}
