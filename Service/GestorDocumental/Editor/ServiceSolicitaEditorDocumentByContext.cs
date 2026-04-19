using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceSolicitaEditorDocumentByContext
    {
        Task<AppResponses<EditorDocumentDetailByContextResponseDto?>> SolicitaEditorDocumentByContextAsync(
            string contextCode,
            long entityId,
            string defaultDbAlias);
    }

    public sealed class ServiceSolicitaEditorDocumentByContext : IServiceSolicitaEditorDocumentByContext
    {
        private readonly ISolicitaEditorContextDefinitionRepository _catalogRepo;
        private readonly ISolicitaEditorDocumentByContextRepository _repo;

        public ServiceSolicitaEditorDocumentByContext(
            ISolicitaEditorContextDefinitionRepository catalogRepo,
            ISolicitaEditorDocumentByContextRepository repo)
        {
            _catalogRepo = catalogRepo;
            _repo = repo;
        }

        public async Task<AppResponses<EditorDocumentDetailByContextResponseDto?>> SolicitaEditorDocumentByContextAsync(
            string contextCode,
            long entityId,
            string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                if (string.IsNullOrWhiteSpace(contextCode)) return Validation("contextCode", "ContextCode requerido");
                if (entityId <= 0) return Validation("entityId", "EntityId requerido");

                var alias = defaultDbAlias.Trim();
                var normalizedCode = contextCode.Trim().ToUpperInvariant();

                var defRes = await _catalogRepo.SolicitaPorContextCodeAsync(normalizedCode, alias);
                if (defRes == null || !defRes.success || defRes.data == null)
                {
                    return new AppResponses<EditorDocumentDetailByContextResponseDto?>
                    {
                        success = false,
                        message = defRes?.message ?? "ContextCode no existe o está inactivo",
                        data = null,
                        errors = defRes?.errors ?? [new AppError { Type = "Validation", Field = "contextCode", Message = "ContextCode no existe o está inactivo" }]
                    };
                }

                var definition = defRes.data;

                var result = await _repo.SolicitaEditorDocumentByContextAsync(definition.ContextDefinitionId, entityId, alias);
                if (result == null) return Error("context", "Sin respuesta del repositorio");

                if (result.success && result.data != null)
                {
                    result.data.Context ??= new EditorDocumentContextResponseDto();
                    result.data.Context.ContextDefinitionId = definition.ContextDefinitionId;
                    result.data.Context.ContextCode = definition.ContextCode;
                    result.data.Context.EntityName = definition.EntityName;
                    result.data.Context.RelationType = definition.RelationType;
                    result.data.Context.EntityId = entityId;
                }

                return result;
            }
            catch (Exception ex)
            {
                return new AppResponses<EditorDocumentDetailByContextResponseDto?>
                {
                    success = false,
                    message = "Inconsistencia general al consultar documento por contexto: " + ex.Message,
                    data = null,
                    errors =
                    [
                        new AppError { Type = "Exception", Field = "contextCode", Message = ex.Message }
                    ]
                };
            }
        }

        private static AppResponses<EditorDocumentDetailByContextResponseDto?> Validation(string field, string message)
            => new AppResponses<EditorDocumentDetailByContextResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Validation", Field = field, Message = message }]
            };

        private static AppResponses<EditorDocumentDetailByContextResponseDto?> Error(string field, string message)
            => new AppResponses<EditorDocumentDetailByContextResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Error", Field = field, Message = message }]
            };
    }
}
