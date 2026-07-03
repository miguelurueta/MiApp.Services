using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.ConfiguracionUpload;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ConfiguracionUpload;
using MiApp.Repository.Repositorio.GestorDocumental.ConfiguracionUpload;

namespace MiApp.Services.Service.GestorDocumental.ConfiguracionUpload
{
    public interface IServiceSolicitaEstructuraConfiguracionUpload
    {
        Task<AppResponses<List<ConfiguracionUploadResponseDto>>> SolicitaEstructuraConfiguracionUploadNameProcesoAsync(
            string nameProceso,
            string defaultDbAlias,
            string? requestId = null);
    }

    public sealed class ServiceSolicitaEstructuraConfiguracionUpload : IServiceSolicitaEstructuraConfiguracionUpload
    {
        private readonly ISolicitaEstructuraConfiguracionUploadNameProcesoRepository _repository;

        public ServiceSolicitaEstructuraConfiguracionUpload(ISolicitaEstructuraConfiguracionUploadNameProcesoRepository repository)
        {
            _repository = repository;
        }

        public async Task<AppResponses<List<ConfiguracionUploadResponseDto>>> SolicitaEstructuraConfiguracionUploadNameProcesoAsync(
            string nameProceso,
            string defaultDbAlias,
            string? requestId = null)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(defaultDbAlias))
                {
                    return Validation("defaultDbAlias", "DefaultDbAlias requerido", requestId);
                }

                if (string.IsNullOrWhiteSpace(nameProceso))
                {
                    return Validation("nameProceso", "NameProceso requerido", requestId);
                }

                var result = await _repository.SolicitaEstructuraConfiguracionUploadNameProcesoAsync(
                    nameProceso.Trim(),
                    defaultDbAlias.Trim());

                if (!result.success)
                {
                    return new AppResponses<List<ConfiguracionUploadResponseDto>>
                    {
                        success = false,
                        message = result.message,
                        data = [],
                        meta = BuildMeta("repository_error", requestId),
                        errors = result.errors
                    };
                }

                return new AppResponses<List<ConfiguracionUploadResponseDto>>
                {
                    success = true,
                    message = result.message,
                    data = (result.data ?? []).Select(MapToDto).ToList(),
                    meta = null,
                    errors = []
                };
            }
            catch
            {
                return new AppResponses<List<ConfiguracionUploadResponseDto>>
                {
                    success = false,
                    message = "Error al ejecutar SolicitaEstructuraConfiguracionUploadNameProceso",
                    data = [],
                    meta = BuildMeta("exception", requestId),
                    errors =
                    [
                        new AppError
                        {
                            Type = "Exception",
                            Field = "defaultDbAlias",
                            Message = "Error interno consultando configuracion upload"
                        }
                    ]
                };
            }
        }

        private static AppResponses<List<ConfiguracionUploadResponseDto>> Validation(
            string field,
            string message,
            string? requestId)
        {
            return new AppResponses<List<ConfiguracionUploadResponseDto>>
            {
                success = false,
                message = message,
                data = [],
                meta = BuildMeta("validation", requestId),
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

        private static ConfiguracionUploadResponseDto MapToDto(RaConfiguracionUploadModel row)
        {
            return new ConfiguracionUploadResponseDto
            {
                IdConfigUploadGestion = row.IdConfigUploadGestion,
                ExtensionUpload = row.ExtensionUpload,
                LengUpload = row.LengUpload,
                NameProceso = row.NameProceso,
                EstadoProceso = row.EstadoProceso
            };
        }

        private static AppMeta BuildMeta(string status, string? requestId)
        {
            return new AppMeta
            {
                Status = status,
                RequestId = string.IsNullOrWhiteSpace(requestId) ? null : requestId
            };
        }
    }
}
