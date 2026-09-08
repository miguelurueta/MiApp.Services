using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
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
            var message = BuildTechnicalMessage(descriptor.TechnicalMessage, detail);

            return new AppResponses<T?>
            {
                success = false,
                message = message,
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

        private static string BuildTechnicalMessage(string technicalMessage, string detail)
        {
            if (string.IsNullOrWhiteSpace(detail))
            {
                return technicalMessage;
            }

            return detail.StartsWith(technicalMessage, StringComparison.OrdinalIgnoreCase)
                ? detail
                : $"{technicalMessage}: {detail}";
        }
    }
}
