using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Linq;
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
            string defaultDbAlias);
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
            string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                if (string.IsNullOrWhiteSpace(contextCode)) return Validation("contextCode", "ContextCode requerido");
                if (entityId <= 0) return Validation("entityId", "EntityId requerido");

                var alias = defaultDbAlias.Trim();
                var normalizedContextCode = contextCode.Trim().ToUpperInvariant();

                var preferValue = string.IsNullOrWhiteSpace(prefer) ? "existing" : prefer.Trim().ToLowerInvariant();
                if (preferValue != "existing" && preferValue != "initial")
                {
                    return Validation("prefer", "Prefer inválido. Valores permitidos: existing|initial");
                }

                var ctxDefRes = await _contextCatalog.SolicitaPorContextCodeAsync(normalizedContextCode, alias);
                if (ctxDefRes == null || !ctxDefRes.success || ctxDefRes.data == null)
                {
                    return new AppResponses<EditorResolveDocumentResponseDto?>
                    {
                        success = false,
                        message = ctxDefRes?.message ?? "ContextCode no existe o está inactivo",
                        data = null,
                        errors = ctxDefRes?.errors ?? [new AppError { Type = "Validation", Field = "contextCode", Message = "ContextCode no existe o está inactivo" }]
                    };
                }

                var ctxDef = ctxDefRes.data;

                var countRes = await _docByContextRepo.CountActiveByContextAsync(ctxDef.ContextDefinitionId, entityId, alias);
                if (countRes == null || !countRes.success)
                {
                    return new AppResponses<EditorResolveDocumentResponseDto?>
                    {
                        success = false,
                        message = countRes?.message ?? "Error contando documentos por contexto",
                        data = null,
                        errors = countRes?.errors ?? []
                    };
                }

                var count = countRes.data;
                if (count > 1)
                {
                    return Conflict("contextCode", "Existen múltiples documentos para el contexto y no hay criterio determinístico definido");
                }

                if (count == 1)
                {
                    if (preferValue == "existing")
                    {
                        var docRes = await _docByContextService.SolicitaEditorDocumentByContextAsync(normalizedContextCode, entityId, alias);
                        if (docRes == null) return Error("contextCode", "Sin respuesta al consultar documento por contexto");
                        if (!docRes.success) return new AppResponses<EditorResolveDocumentResponseDto?> { success = false, message = docRes.message, data = null, errors = docRes.errors };
                        if (docRes.data == null) return Error("contextCode", "Inconsistencia: conteo=1 pero el documento no se pudo resolver");

                        var templateDefinition = docRes.data.TemplateId.GetValueOrDefault(0);
                        var templateCodeResolved = string.Empty;
                        if (templateDefinition > 0)
                        {
                            var defRes = await _templatesRepo.GetDefinitionByIdAsync(templateDefinition, alias);
                            if (defRes != null && defRes.success && defRes.data != null)
                            {
                                templateCodeResolved = defRes.data.TemplateCode;
                            }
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
                                TemplateCode = templateCodeResolved,
                                Html = docRes.data.DocumentHtml,
                                Images = docRes.data.Images.ToList(),
                                TokensResueltos = null
                            },
                            errors = Array.Empty<object>()
                        };
                    }

                    // prefer=initial
                    if (!ctxDef.AllowMultipleDocuments || ctxDef.RequiresUniqueEntity)
                    {
                        return Conflict("prefer", "Ya existe un documento y el contexto no permite crear uno nuevo");
                    }
                }

                // initial (cuando count==0 o prefer=initial permitido)
                if (idTareaWf <= 0)
                {
                    return Validation("idTareaWf", "IdTareaWf requerido cuando se necesita carga inicial");
                }

                var initRes = await _initialContentService.GetInitialContentAsync(idTareaWf, normalizedContextCode, entityId, alias, templateDefinitionId, templateCode);
                if (initRes == null) return Error("contextCode", "Sin respuesta al consultar contenido inicial");
                if (!initRes.success) return new AppResponses<EditorResolveDocumentResponseDto?> { success = false, message = initRes.message, data = null, errors = initRes.errors };
                if (initRes.data == null) return Error("contextCode", "Sin contenido inicial");

                long templateDefinitionIdResolved = 0;
                var initTemplateCode = initRes.data.TemplateCode?.Trim().ToUpperInvariant();
                if (!string.IsNullOrWhiteSpace(initTemplateCode))
                {
                    var defRes = await _templatesRepo.GetDefinitionByCodeAsync(initTemplateCode, alias);
                    if (defRes != null && defRes.success && defRes.data != null)
                    {
                        templateDefinitionIdResolved = defRes.data.TemplateDefinitionId;
                    }
                }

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
                        TemplateCode = initRes.data.TemplateCode,
                        Html = initRes.data.HtmlInicial,
                        Images = [],
                        TokensResueltos = initRes.data.TokensResueltos
                    },
                    errors = Array.Empty<object>()
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<EditorResolveDocumentResponseDto?>
                {
                    success = false,
                    message = "Error resolviendo documento/editor: " + ex.Message,
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "contextCode", Message = ex.Message }]
                };
            }
        }

        private static AppResponses<EditorResolveDocumentResponseDto?> Validation(string field, string message)
            => new AppResponses<EditorResolveDocumentResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Validation", Field = field, Message = message }]
            };

        private static AppResponses<EditorResolveDocumentResponseDto?> Conflict(string field, string message)
            => new AppResponses<EditorResolveDocumentResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Conflict", Field = field, Message = message }]
            };

        private static AppResponses<EditorResolveDocumentResponseDto?> Error(string field, string message)
            => new AppResponses<EditorResolveDocumentResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Error", Field = field, Message = message }]
            };
    }
}