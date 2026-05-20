using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.PermisosVisorPdf;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.PermisosVisorPdf;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.PermisosVisorPdf
{
    public interface IPermisosVisorPdfService
    {
        Task<AppResponses<VisorPdfPermissionsResponseDto>> GetMyPermissionsAsync(string codigoImpl, int idUsuario, string defaultDbAlias);
        Task<AppResponses<VisorPdfPermissionsResponseDto>> GetUserPermissionsAsync(string codigoImpl, int idUsuarioObjetivo, string defaultDbAlias);
        Task<AppResponses<SimpleOperationResultDto>> UpsertUserOverridesAsync(string codigoImpl, int idUsuarioObjetivo, UpsertUserOverridesRequestDto request, string defaultDbAlias);
        Task<AppResponses<SimpleOperationResultDto>> DeleteUserOverrideAsync(string codigoImpl, int idUsuarioObjetivo, string codigoPermiso, string defaultDbAlias);
    }

    public sealed class PermisosVisorPdfService : IPermisosVisorPdfService
    {
        private readonly IPermisosVisorPdfRepository _repository;
        private readonly ILogger<PermisosVisorPdfService> _logger;

        public PermisosVisorPdfService(
            IPermisosVisorPdfRepository repository,
            ILogger<PermisosVisorPdfService> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<AppResponses<VisorPdfPermissionsResponseDto>> GetMyPermissionsAsync(string codigoImpl, int idUsuario, string defaultDbAlias)
        {
            try
            {
                if (idUsuario <= 0)
                {
                    return ValidationPermissions("usuarioid", "IdUsuario invalido");
                }

                _logger.LogInformation("PermisosVisorPdf.GetMyPermissionsAsync start usuarioid={UsuarioId} alias={Alias} impl={CodigoImpl}", idUsuario, defaultDbAlias, codigoImpl);
                var result = await _repository.GetEffectivePermissionsAsync(codigoImpl, idUsuario, defaultDbAlias);
                _logger.LogInformation("PermisosVisorPdf.GetMyPermissionsAsync end success={Success} total={Total}", result.success, result.data?.Permissions?.Count ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PermisosVisorPdf.GetMyPermissionsAsync error");
                return ErrorPermissions("service", ex.Message);
            }
        }

        public async Task<AppResponses<VisorPdfPermissionsResponseDto>> GetUserPermissionsAsync(string codigoImpl, int idUsuarioObjetivo, string defaultDbAlias)
        {
            try
            {
                if (idUsuarioObjetivo <= 0)
                {
                    return ValidationPermissions("idUsuario", "IdUsuario objetivo invalido");
                }

                _logger.LogInformation("PermisosVisorPdf.GetUserPermissionsAsync start usuarioObjetivo={UsuarioId} alias={Alias} impl={CodigoImpl}", idUsuarioObjetivo, defaultDbAlias, codigoImpl);
                var result = await _repository.GetEffectivePermissionsAsync(codigoImpl, idUsuarioObjetivo, defaultDbAlias);
                _logger.LogInformation("PermisosVisorPdf.GetUserPermissionsAsync end success={Success} total={Total}", result.success, result.data?.Permissions?.Count ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PermisosVisorPdf.GetUserPermissionsAsync error");
                return ErrorPermissions("service", ex.Message);
            }
        }

        public async Task<AppResponses<SimpleOperationResultDto>> UpsertUserOverridesAsync(string codigoImpl, int idUsuarioObjetivo, UpsertUserOverridesRequestDto request, string defaultDbAlias)
        {
            try
            {
                if (idUsuarioObjetivo <= 0)
                {
                    return ValidationOperation("idUsuario", "IdUsuario objetivo invalido");
                }

                if (request == null)
                {
                    return ValidationOperation("request", "Request requerido");
                }

                _logger.LogInformation("PermisosVisorPdf.UpsertUserOverridesAsync start usuarioObjetivo={UsuarioId} alias={Alias} impl={CodigoImpl}", idUsuarioObjetivo, defaultDbAlias, codigoImpl);
                var result = await _repository.UpsertUserOverridesAsync(codigoImpl, idUsuarioObjetivo, request.Overrides, defaultDbAlias);
                _logger.LogInformation("PermisosVisorPdf.UpsertUserOverridesAsync end success={Success} procesados={Procesados}", result.success, result.data?.Procesados ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PermisosVisorPdf.UpsertUserOverridesAsync error");
                return ErrorOperation("service", ex.Message);
            }
        }

        public async Task<AppResponses<SimpleOperationResultDto>> DeleteUserOverrideAsync(string codigoImpl, int idUsuarioObjetivo, string codigoPermiso, string defaultDbAlias)
        {
            try
            {
                if (idUsuarioObjetivo <= 0)
                {
                    return ValidationOperation("idUsuario", "IdUsuario objetivo invalido");
                }

                if (string.IsNullOrWhiteSpace(codigoPermiso))
                {
                    return ValidationOperation("codigoPermiso", "CodigoPermiso requerido");
                }

                _logger.LogInformation("PermisosVisorPdf.DeleteUserOverrideAsync start usuarioObjetivo={UsuarioId} alias={Alias} impl={CodigoImpl} permiso={CodigoPermiso}", idUsuarioObjetivo, defaultDbAlias, codigoImpl, codigoPermiso);
                var result = await _repository.DeleteUserOverrideAsync(codigoImpl, idUsuarioObjetivo, codigoPermiso, defaultDbAlias);
                _logger.LogInformation("PermisosVisorPdf.DeleteUserOverrideAsync end success={Success} procesados={Procesados}", result.success, result.data?.Procesados ?? 0);
                return result;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "PermisosVisorPdf.DeleteUserOverrideAsync error");
                return ErrorOperation("service", ex.Message);
            }
        }

        private static AppResponses<VisorPdfPermissionsResponseDto> ValidationPermissions(string field, string message)
        {
            return new AppResponses<VisorPdfPermissionsResponseDto>
            {
                success = false,
                message = message,
                data = new VisorPdfPermissionsResponseDto(),
                meta = new AppMeta { Status = "validation" },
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

        private static AppResponses<VisorPdfPermissionsResponseDto> ErrorPermissions(string field, string details)
        {
            return new AppResponses<VisorPdfPermissionsResponseDto>
            {
                success = false,
                message = "Error consultando permisos",
                data = new VisorPdfPermissionsResponseDto(),
                meta = new AppMeta { Status = "error" },
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Field = field,
                        Message = details
                    }
                ]
            };
        }

        private static AppResponses<SimpleOperationResultDto> ValidationOperation(string field, string message)
        {
            return new AppResponses<SimpleOperationResultDto>
            {
                success = false,
                message = message,
                data = new SimpleOperationResultDto(),
                meta = new AppMeta { Status = "validation" },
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

        private static AppResponses<SimpleOperationResultDto> ErrorOperation(string field, string details)
        {
            return new AppResponses<SimpleOperationResultDto>
            {
                success = false,
                message = "Error operando overrides",
                data = new SimpleOperationResultDto(),
                meta = new AppMeta { Status = "error" },
                errors =
                [
                    new AppError
                    {
                        Type = "Exception",
                        Field = field,
                        Message = details
                    }
                ]
            };
        }
    }
}
