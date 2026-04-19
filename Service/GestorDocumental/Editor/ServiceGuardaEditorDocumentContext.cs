using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceGuardaEditorDocumentContext
    {
        Task<AppResponses<RaEditorDocumentContext?>> GuardaEditorDocumentContextAsync(GuardaEditorDocumentContextDto request, string defaultDbAlias);
    }

    public sealed class ServiceGuardaEditorDocumentContext : IServiceGuardaEditorDocumentContext
    {
        private readonly ISolicitaEditorContextDefinitionRepository _contextDefinitionRepository;
        private readonly IGuardaEditorDocumentContextRepository _contextRepository;

        public ServiceGuardaEditorDocumentContext(
            ISolicitaEditorContextDefinitionRepository contextDefinitionRepository,
            IGuardaEditorDocumentContextRepository contextRepository)
        {
            _contextDefinitionRepository = contextDefinitionRepository;
            _contextRepository = contextRepository;
        }

        public async Task<AppResponses<RaEditorDocumentContext?>> GuardaEditorDocumentContextAsync(GuardaEditorDocumentContextDto request, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                if (request == null) return Validation("request", "Request requerido");
                if (request.DocumentId <= 0) return Validation("DocumentId", "DocumentId requerido");
                if (string.IsNullOrWhiteSpace(request.ContextCode)) return Validation("ContextCode", "ContextCode requerido");
                if (request.EntityId <= 0) return Validation("EntityId", "EntityId requerido");

                var alias = defaultDbAlias.Trim();
                var contextCode = request.ContextCode.Trim();

                var defRes = await _contextDefinitionRepository.SolicitaPorContextCodeAsync(contextCode, alias);
                if (!defRes.success || defRes.data == null)
                {
                    return defRes.success
                        ? Validation("ContextCode", "ContextCode no existe o está inactivo")
                        : new AppResponses<RaEditorDocumentContext?>
                        {
                            success = false,
                            message = defRes.message,
                            data = null,
                            errors = defRes.errors
                        };
                }

                var definition = defRes.data;

                // Regla mínima exigida: requires_unique_entity
                if (definition.RequiresUniqueEntity || !definition.AllowMultipleDocuments)
                {
                    var activeByEntity = await _contextRepository.TryGetActiveByEntityAsync(definition.ContextDefinitionId, request.EntityId, alias);
                    if (!activeByEntity.success) return CopyError(activeByEntity, "Error validando unicidad por entidad");

                    if (activeByEntity.data != null && activeByEntity.data.DocumentId != request.DocumentId)
                    {
                        return Validation("EntityId", "Este EntityId ya tiene un documento asociado para este ContextCode");
                    }
                }

                if (!definition.AllowMultipleContextsPerDocument)
                {
                    var activeByDoc = await _contextRepository.TryGetActiveByDocumentAndDefinitionAsync(request.DocumentId, definition.ContextDefinitionId, alias);
                    if (!activeByDoc.success) return CopyError(activeByDoc, "Error validando unicidad por documento");

                    if (activeByDoc.data != null && activeByDoc.data.EntityId != request.EntityId)
                    {
                        return Validation("DocumentId", "Este DocumentId ya tiene un contexto activo para este ContextCode");
                    }
                }

                return await _contextRepository.GuardaEditorDocumentContextAsync(
                    request.DocumentId,
                    definition.ContextDefinitionId,
                    request.EntityId,
                    request.CreatedBy,
                    alias);
            }
            catch (Exception ex)
            {
                return new AppResponses<RaEditorDocumentContext?>
                {
                    success = false,
                    message = "Inconsistencia general al guardar contexto: " + ex.Message,
                    data = null,
                    errors =
                    [
                        new AppError { Type = "Exception", Field = "defaultDbAlias", Message = ex.Message }
                    ]
                };
            }
        }

        private static AppResponses<RaEditorDocumentContext?> CopyError(AppResponses<RaEditorDocumentContext?> source, string fallbackMessage)
        {
            return new AppResponses<RaEditorDocumentContext?>
            {
                success = false,
                message = string.IsNullOrWhiteSpace(source.message) ? fallbackMessage : source.message,
                data = null,
                errors = source.errors
            };
        }

        private static AppResponses<RaEditorDocumentContext?> Validation(string field, string message)
            => new AppResponses<RaEditorDocumentContext?>
            {
                success = false,
                message = message,
                data = null,
                errors =
                [
                    new AppError { Type = "Validation", Field = field, Message = message }
                ]
            };
    }
}
