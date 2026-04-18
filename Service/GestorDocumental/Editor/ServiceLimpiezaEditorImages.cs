using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceLimpiezaEditorImages
    {
        Task<AppResponses<LimpiezaEditorImagesResponseDto?>> LimpiaImagenesHuerfanasAsync(LimpiezaEditorImagesRequestDto request, string defaultDbAlias);
    }

    public sealed class ServiceLimpiezaEditorImages : IServiceLimpiezaEditorImages
    {
        private const int MaxLimit = 5000;

        private readonly ILimpiezaEditorImagesRepository _repository;

        public ServiceLimpiezaEditorImages(ILimpiezaEditorImagesRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<LimpiezaEditorImagesResponseDto?>> LimpiaImagenesHuerfanasAsync(LimpiezaEditorImagesRequestDto request, string defaultDbAlias)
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

                var olderThanMinutes = request.OlderThanMinutes ?? 0;

                if (olderThanMinutes < 0)
                {
                    return Validation("olderThanMinutes", "OlderThanMinutes inválido");
                }

                if (request.Limit < 0)
                {
                    return Validation("limit", "Limit inválido");
                }

                if (request.Limit > MaxLimit)
                {
                    return Validation("limit", $"Limit excede máximo permitido ({MaxLimit})");
                }

                var solicitadas = await _repository.SolicitaImagenesHuerfanasAsync(olderThanMinutes, request.Limit, defaultDbAlias.Trim());
                if (!solicitadas.success)
                {
                    return new AppResponses<LimpiezaEditorImagesResponseDto?>
                    {
                        success = false,
                        message = solicitadas.message,
                        data = null,
                        errors = solicitadas.errors
                    };
                }

                var items = solicitadas.data ?? [];
                var ids = items.Select(i => i.ImageId).Where(id => id > 0).Distinct().ToList();

                var totalDetected = ids.Count;
                var totalMarked = 0;

                if (!request.DryRun && totalDetected > 0)
                {
                    var marked = await _repository.MarcaImagenesComoEliminadasAsync(ids, defaultDbAlias.Trim());
                    if (!marked.success)
                    {
                        return new AppResponses<LimpiezaEditorImagesResponseDto?>
                        {
                            success = false,
                            message = marked.message,
                            data = null,
                            errors = marked.errors
                        };
                    }

                    totalMarked = marked.data;
                }

                return new AppResponses<LimpiezaEditorImagesResponseDto?>
                {
                    success = true,
                    message = "OK",
                    data = new LimpiezaEditorImagesResponseDto
                    {
                        TotalOrphansDetected = totalDetected,
                        TotalMarkedAsDeleted = totalMarked,
                        ImageIds = ids,
                        DryRun = request.DryRun,
                        OlderThanMinutes = olderThanMinutes,
                        Limit = request.Limit
                    },
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<LimpiezaEditorImagesResponseDto?>
                {
                    success = false,
                    message = "Error al ejecutar limpieza de imágenes",
                    data = null,
                    errors = [new AppError { Type = "Exception", Field = "cleanup", Message = ex.Message }]
                };
            }
        }

        private static AppResponses<LimpiezaEditorImagesResponseDto?> Validation(string field, string message)
        {
            return new AppResponses<LimpiezaEditorImagesResponseDto?>
            {
                success = false,
                message = message,
                data = null,
                errors = [new AppError { Type = "Validation", Field = field, Message = message }]
            };
        }
    }
}
