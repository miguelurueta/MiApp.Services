using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceResolveEditorDocument
    {
        Task<AppResponses<EditorResolveDocumentResponseDto?>> ResolveAsync(
            long idTareaWf,
            string contextCode,
            long entityId,
            long? templateDefinitionId,
            string? templateCode,
            string? prefer,
            string defaultDbAlias,
            string? requestId = null,
            CancellationToken cancellationToken = default);
    }

    public sealed class ServiceResolveEditorDocument : IServiceResolveEditorDocument
    {
        private readonly ISolicitaEditorContextDefinitionRepository _contextCatalog;
        private readonly ISolicitaEditorDocumentByContextRepository _docByContextRepo;
        private readonly ITemplateDefinitionsRepository _templatesRepo;

        private readonly IServiceSolicitaEditorDocumentByContext _docByContextService;
        private readonly IServiceInitialContentEditor _initialContentService;

        public ServiceResolveEditorDocument(
            ISolicitaEditorContextDefinitionRepository contextCatalog,
            ISolicitaEditorDocumentByContextRepository docByContextRepo,
            ITemplateDefinitionsRepository templatesRepo,
            IServiceSolicitaEditorDocumentByContext docByContextService,
            IServiceInitialContentEditor initialContentService)
        {
            _contextCatalog = contextCatalog;
            _docByContextRepo = docByContextRepo;
            _templatesRepo = templatesRepo;
            _docByContextService = docByContextService;
            _initialContentService = initialContentService;
        }

        public async Task<AppResponses<EditorResolveDocumentResponseDto?>> ResolveAsync(
            long idTareaWf,
            string contextCode,
            long entityId,
            long? templateDefinitionId,
            string? templateCode,
            string? prefer,
            string defaultDbAlias,
            string? requestId = null,
            CancellationToken cancellationToken = default)
        {
            var effectiveRequestId = EditorDocumentErrorResponseFactory.EnsureRequestId(requestId);
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Failure(EditorDocumentErrorCatalog.AliasInvalid, effectiveRequestId);
                if (string.IsNullOrWhiteSpace(contextCode)) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "contextCode");
                if (entityId <= 0) return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "entityId");
                cancellationToken.ThrowIfCancellationRequested();

                var alias = defaultDbAlias.Trim();
                var normalizedContextCode = contextCode.Trim().ToUpperInvariant();

                var preferValue = string.IsNullOrWhiteSpace(prefer) ? "existing" : prefer.Trim().ToLowerInvariant();
                if (preferValue != "existing" && preferValue != "initial")
                {
                    return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "prefer");
                }

                var ctxDefRes = await _contextCatalog.SolicitaPorContextCodeAsync(normalizedContextCode, alias);
                if (ctxDefRes == null || !ctxDefRes.success || ctxDefRes.data == null)
                {
                    return Failure(EditorDocumentErrorCatalog.ContextNotFound, effectiveRequestId);
                }

                var ctxDef = ctxDefRes.data;

                var countRes = await _docByContextRepo.CountActiveByContextAsync(ctxDef.ContextDefinitionId, entityId, alias);
                if (countRes == null || !countRes.success)
                {
                    return Failure(EditorDocumentErrorCatalog.Unexpected, effectiveRequestId);
                }

                var count = countRes.data;
                if (count > 1)
                {
                    return Failure(EditorDocumentErrorCatalog.MultipleDocuments, effectiveRequestId);
                }

                if (count == 1)
                {
                    if (preferValue == "existing")
                    {
                        var docRes = await _docByContextService.SolicitaEditorDocumentByContextAsync(normalizedContextCode, entityId, alias);
                        if (docRes?.success != true || docRes.data == null)
                            return Failure(EditorDocumentErrorCatalog.DocumentNotFound, effectiveRequestId);
                        if (docRes.data.DocumentId <= 0)
                            return Failure(EditorDocumentErrorCatalog.DocumentNotFound, effectiveRequestId);

                        var templateDefinition = docRes.data.TemplateId;
                        var existingTemplateVersion = docRes.data.TemplateVersion;
                        if (!IsValidTemplatePair(templateDefinition, existingTemplateVersion))
                            return Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId);

                        string? templateCodeResolved = null;
                        if (templateDefinition.HasValue)
                        {
                            var defRes = await _templatesRepo.GetDefinitionByIdAsync(templateDefinition.Value, alias);
                            if (defRes?.success != true || defRes.data == null)
                                return Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId);
                            templateCodeResolved = defRes.data.TemplateCode;
                        }

                        return new AppResponses<EditorResolveDocumentResponseDto?>
                        {
                            success = true,
                            message = "OK",
                            data = new EditorResolveDocumentResponseDto
                            {
                                Mode = "existing",
                                ContextCode = normalizedContextCode,
                                EntityId = entityId,
                                DocumentId = docRes.data.DocumentId,
                                TemplateDefinitionId = templateDefinition,
                                TemplateVersion = existingTemplateVersion,
                                TemplateCode = templateCodeResolved,
                                Html = docRes.data.DocumentHtml,
                                Images = docRes.data.Images.ToList(),
                                TokensResueltos = null
                            },
                            meta = SuccessMeta(effectiveRequestId),
                            errors = Array.Empty<object>()
                        };
                    }

                    // prefer=initial
                    if (!ctxDef.AllowMultipleDocuments || ctxDef.RequiresUniqueEntity)
                    {
                        return Failure(EditorDocumentErrorCatalog.DocumentContextMismatch, effectiveRequestId, "prefer");
                    }
                }

                // initial (cuando count==0 o prefer=initial permitido)
                if (idTareaWf <= 0)
                {
                    return Failure(EditorDocumentErrorCatalog.RequestInvalid, effectiveRequestId, "idTareaWf");
                }

                var initRes = await _initialContentService.GetInitialContentAsync(idTareaWf, normalizedContextCode, entityId, alias, templateDefinitionId, templateCode);
                if (initRes?.success != true || initRes.data == null)
                    return Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId);

                long? templateDefinitionIdResolved = null;
                int? templateVersionResolved = null;
                string? templateCodeResolvedInitial = null;
                var initTemplateCode = initRes.data.TemplateCode?.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(initTemplateCode))
                {
                    var defRes = await _templatesRepo.GetDefinitionByCodeAsync(initTemplateCode, alias);
                    if (defRes?.success != true || defRes.data == null ||
                        defRes.data.TemplateDefinitionId <= 0 || initRes.data.TemplateVersion <= 0)
                        return Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId);

                    templateDefinitionIdResolved = defRes.data.TemplateDefinitionId;
                    templateVersionResolved = initRes.data.TemplateVersion;
                    templateCodeResolvedInitial = initRes.data.TemplateCode;
                }
                else if (initRes.data.TemplateVersion > 0)
                    return Failure(EditorDocumentErrorCatalog.TemplateResolutionInvalid, effectiveRequestId);

                return new AppResponses<EditorResolveDocumentResponseDto?>
                {
                    success = true,
                    message = "OK",
                    data = new EditorResolveDocumentResponseDto
                    {
                        Mode = "initial",
                        ContextCode = initRes.data.ContextCode,
                        EntityId = initRes.data.EntityId,
                        DocumentId = null,
                        TemplateDefinitionId = templateDefinitionIdResolved,
                        TemplateVersion = templateVersionResolved,
                        TemplateCode = templateCodeResolvedInitial,
                        Html = initRes.data.HtmlInicial,
                        Images = [],
                        TokensResueltos = initRes.data.TokensResueltos
                    },
                    meta = SuccessMeta(effectiveRequestId),
                    errors = Array.Empty<object>()
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception)
            {
                return Failure(EditorDocumentErrorCatalog.Unexpected, effectiveRequestId);
            }
        }

        private static bool IsValidTemplatePair(long? templateId, int? templateVersion)
            => (!templateId.HasValue && !templateVersion.HasValue) ||
               (templateId.GetValueOrDefault() > 0 && templateVersion.GetValueOrDefault() > 0);

        private static AppMeta SuccessMeta(string requestId)
            => new() { Status = "ok", RequestId = requestId, ResponseVersion = "1.0", Total = 1 };

        private static AppResponses<EditorResolveDocumentResponseDto?> Failure(string code, string requestId, string? field = null)
            => EditorDocumentErrorResponseFactory.Build<EditorResolveDocumentResponseDto?>(code, requestId, field);

    }
}
