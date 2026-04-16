using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceGuardaEditorImage
    {
        Task<AppResponses<GuardaEditorImageResponseDto?>> GuardaEditorImageAsync(
            byte[] fileBytes,
            string fileName,
            string contentType,
            string defaultDbAlias,
            string? createdBy = null);
    }

    public sealed class ServiceGuardaEditorImage : IServiceGuardaEditorImage
    {
        private static readonly HashSet<string> AllowedContentTypes =
        [
            "image/png",
            "image/jpeg",
            "image/jpg",
            "image/webp"
        ];

        // 5MB default
        private const long MaxBytes = 5 * 1024 * 1024;

        private readonly IGuardaEditorImageRepository _repository;

        public ServiceGuardaEditorImage(IGuardaEditorImageRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<GuardaEditorImageResponseDto?>> GuardaEditorImageAsync(
            byte[] fileBytes,
            string fileName,
            string contentType,
            string defaultDbAlias,
            string? createdBy = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido");
                }

                if (fileBytes == null || fileBytes.Length == 0)
                {
                    return Validation("file", "Archivo requerido");
                }

                if (fileBytes.Length > MaxBytes)
                {
                    return Validation("file", "Archivo excede el tamaño máximo");
                }

                if (string.IsNullOrWhiteSpace(contentType) || !AllowedContentTypes.Contains(contentType.Trim().ToLowerInvariant()))
                {
                    return Validation("contentType", "ContentType no permitido");
                }

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    return Validation("fileName", "FileName requerido");
                }

                var entity = new RaEditorDocumentImage
                {
                    ImageUid = Guid.NewGuid().ToString("N"),
                    FileName = fileName,
                    ContentType = contentType,
                    FileSize = fileBytes.Length,
                    StorageTypeCode = "db",
                    ImageBytes = fileBytes,
                    PublicUrl = null,
                    StoragePath = null,
                    CreatedBy = createdBy,
                    CreatedAt = DateTime.UtcNow
                };

                var result = await _repository.GuardaEditorImageAsync(entity, defaultDbAlias.Trim());
                if (!result.success || result.data == null)
                {
                    return new AppResponses<GuardaEditorImageResponseDto?>
                    {
                        success = false,
                        message = result.message,
                        data = null,
                        errors = result.errors
                    };
                }

                return new AppResponses<GuardaEditorImageResponseDto?>
                {
                    success = true,
                    message = "YES",
                    data = new GuardaEditorImageResponseDto
                    {
                        ImageId = result.data.ImageId,
                        ImageUid = result.data.ImageUid,
                        FileName = result.data.FileName,
                        ContentType = result.data.ContentType,
                        FileSize = result.data.FileSize,
                        StorageTypeCode = result.data.StorageTypeCode,
                        PublicUrl = result.data.PublicUrl
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<GuardaEditorImageResponseDto?>
                {
                    success = false,
                    message = "Error al ejecutar GuardaEditorImage",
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

        private static AppResponses<GuardaEditorImageResponseDto?> Validation(string field, string message)
        {
            return new AppResponses<GuardaEditorImageResponseDto?>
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
