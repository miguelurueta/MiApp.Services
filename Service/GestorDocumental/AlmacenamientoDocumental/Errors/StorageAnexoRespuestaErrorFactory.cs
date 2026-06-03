using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Enums;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors
{
    public interface IStorageAnexoRespuestaErrorFactory
    {
        AppResponses<T?> Build<T>(string code, string? requestId, string? field = null, string? technicalDetail = null, object? data = null);

        StorageError ToStorageError(string code, string? technicalDetail = null, StoragePhase phase = StoragePhase.Validation);

        int ResolveHttpStatus(string code);
    }

    public sealed class StorageAnexoRespuestaErrorFactory : IStorageAnexoRespuestaErrorFactory
    {
        public AppResponses<T?> Build<T>(
            string code,
            string? requestId,
            string? field = null,
            string? technicalDetail = null,
            object? data = null)
        {
            var descriptor = StorageAnexoRespuestaErrorCatalog.Resolve(code);
            var effectiveRequestId = StorageErrorResponseFactory.EnsureRequestId(requestId);
            var detail = StorageErrorResponseFactory.Sanitize(technicalDetail);
            var message = string.IsNullOrWhiteSpace(detail)
                ? descriptor.TechnicalMessage
                : $"{descriptor.TechnicalMessage}: {detail}";

            return new AppResponses<T?>
            {
                success = false,
                message = $"{message} | code={descriptor.Code} | requestId={effectiveRequestId}",
                data = data is T typed ? typed : default,
                meta = new AppMeta
                {
                    Status = descriptor.MetaStatus,
                    RequestId = effectiveRequestId
                },
                errors = new object[]
                {
                    new AppError
                    {
                        Type = descriptor.Type,
                        Code = descriptor.Code,
                        Field = string.IsNullOrWhiteSpace(field) ? "anexoRespuesta" : field,
                        Message = descriptor.UserMessage,
                        UserMessage = descriptor.UserMessage
                    }
                }
            };
        }

        public StorageError ToStorageError(
            string code,
            string? technicalDetail = null,
            StoragePhase phase = StoragePhase.Validation)
        {
            var descriptor = StorageAnexoRespuestaErrorCatalog.Resolve(code);
            var detail = StorageErrorResponseFactory.Sanitize(technicalDetail);

            return new StorageError
            {
                Code = descriptor.Code,
                Message = string.IsNullOrWhiteSpace(detail)
                    ? descriptor.TechnicalMessage
                    : $"{descriptor.TechnicalMessage}: {detail}",
                Phase = phase
            };
        }

        public int ResolveHttpStatus(string code)
        {
            return StorageAnexoRespuestaErrorCatalog.Resolve(code).HttpStatus;
        }
    }
}
