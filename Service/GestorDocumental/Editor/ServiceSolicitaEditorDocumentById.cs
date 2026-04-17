using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceSolicitaEditorDocumentById
    {
        Task<AppResponses<EditorDocumentDetailResponseDto?>> SolicitaByIdAsync(long documentId, string defaultDbAlias);
    }

    public sealed class ServiceSolicitaEditorDocumentById : IServiceSolicitaEditorDocumentById
    {
        private readonly ISolicitaEditorDocumentByIdRepository _repo;

        public ServiceSolicitaEditorDocumentById(ISolicitaEditorDocumentByIdRepository repo)
        {
            _repo = repo;
        }

        public async Task<AppResponses<EditorDocumentDetailResponseDto?>> SolicitaByIdAsync(long documentId, string defaultDbAlias)
        {
            try
            {
                if (documentId <= 0)
                {
                    return Validation("documentId", "DocumentId requerido");
                }

                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "Alias de base de datos requerido");
                }

                return await _repo.SolicitaByIdAsync(documentId, defaultDbAlias.Trim());
            }
            catch (Exception ex)
            {
                return new AppResponses<EditorDocumentDetailResponseDto?>
                {
                    success = false,
                    message = "Inconsistencia general al consultar documento " + ex.Message,
                    data = null,
                    errors = new object[]
                    {
                        new AppError
                        {
                            Type = "Exception",
                            Field = "documentId",
                            Message = ex.Message
                        }
                    }
                };
            }
        }

        private static AppResponses<EditorDocumentDetailResponseDto?> Validation(string field, string message)
        {
            return new AppResponses<EditorDocumentDetailResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = new object[]
                {
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                }
            };
        }
    }
}
