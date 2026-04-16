using AutoMapper;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace MiApp.Services.Service.GestorDocumental.Editor
{
    public interface IServiceSincronizaEditorDocumentImages
    {
        Task<AppResponses<bool>> SincronizaAsync(SincronizaEditorDocumentImagesRequestDto request, string defaultDbAlias);
    }

    public sealed class SincronizaEditorDocumentImagesCommand
    {
        public long DocumentId { get; set; }
        public List<string> ImageUids { get; set; } = new();
    }

    public sealed class ServiceSincronizaEditorDocumentImages : IServiceSincronizaEditorDocumentImages
    {
        private readonly ISincronizaEditorDocumentImagesRepository _repository;
        private readonly IMapper _mapper;

        public ServiceSincronizaEditorDocumentImages(
            ISincronizaEditorDocumentImagesRepository repository,
            IMapper mapper)
        {
            _repository = repository;
            _mapper = mapper;
        }

        public async Task<AppResponses<bool>> SincronizaAsync(SincronizaEditorDocumentImagesRequestDto request, string defaultDbAlias)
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

                if (request.DocumentId <= 0)
                {
                    return Validation("documentId", "DocumentId requerido");
                }

                if (request.ImageUids == null)
                {
                    return Validation("imageUids", "ImageUids requerido");
                }

                var command = _mapper.Map<SincronizaEditorDocumentImagesCommand>(request);

                var repoResult = await _repository.SincronizaAsync(command.DocumentId, command.ImageUids, defaultDbAlias.Trim());
                if (!repoResult.success)
                {
                    return new AppResponses<bool>
                    {
                        success = false,
                        message = repoResult.message,
                        data = false,
                        errors = repoResult.errors
                    };
                }

                return new AppResponses<bool>
                {
                    success = true,
                    message = "OK",
                    data = true,
                    errors = []
                };
            }
            catch (Exception ex)
            {
                return new AppResponses<bool>
                {
                    success = false,
                    message = "Error al ejecutar SincronizaEditorDocumentImages",
                    data = false,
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

        private static AppResponses<bool> Validation(string field, string message)
        {
            return new AppResponses<bool>
            {
                success = false,
                message = message,
                data = false,
                errors =
                [
                    new AppError { Type = "Validation", Field = field, Message = message }
                ]
            };
        }
    }
}
