using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceGuardaEditorDocument
    {
        Task<AppResponses<RaEditorDocument?>> GuardaEditorDocumentAsync(GuardaEditorDocumentRequestDto request, string defaultDbAlias);
    }

    public sealed class ServiceGuardaEditorDocument : IServiceGuardaEditorDocument
    {
        private readonly IGuardaEditorDocumentRepository _repository;

        public ServiceGuardaEditorDocument(IGuardaEditorDocumentRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<RaEditorDocument?>> GuardaEditorDocumentAsync(GuardaEditorDocumentRequestDto request, string defaultDbAlias)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (request == null)
                {
                    return Validation("request", "Request requerido");
                }

                if (string.IsNullOrWhiteSpace(request.DocumentHtml))
                {
                    return Validation("documentHtml", "DocumentHtml requerido");
                }

                var result = await _repository.GuardaEditorDocumentAsync(request, defaultDbAlias.Trim());
                if (!result.success)
                {
                    return new AppResponses<RaEditorDocument?>
                    {
                        success = false,
                        message = result.message,
                        data = null,
                        errors = result.errors
                    };
                }

                return new AppResponses<RaEditorDocument?>
                {
                    success = true,
                    message = result.message,
                    data = result.data,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<RaEditorDocument?>
                {
                    success = false,
                    message = "Error al ejecutar GuardaEditorDocument",
                    data = null,
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "defaultDbAlias",
                            Message = ex.Message
                        }
                    ]
                };
            }
        }

        private static AppResponses<RaEditorDocument?> Validation(string field, string message)
        {
            return new AppResponses<RaEditorDocument?>
            {
                success = false,
                message = message,
                data = null,
                errors =
                [
                    new AppError
                    {
                        Type = "Validation",
                        Field = field,
                        Message = message
                    }
                ]
            };
        }
    }
}
