using MiApp.DTOs.DTOs.Radicacion.PlantillaValidacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Services.Service.Radicacion.PlantillaValidacion.Errors;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.Radicacion.PlantillaValidacion
{
    public interface ITercerosPlantillaValidacionPermissionService
    {
        TerceroPermisosDto ObtenerPermisos();
        AppResponses<TerceroFormularioResponseDto>? ValidarFormulario(TerceroFormularioRequestDto request, string requestId);
        AppResponses<List<TerceroCampoAutocompleteOptionDto>>? ValidarAutocomplete(string requestId);
        AppResponses<TerceroOperacionResponseDto>? ValidarCrear(string requestId);
        AppResponses<TerceroOperacionResponseDto>? ValidarEditar(string requestId);
        AppResponses<TerceroOperacionResponseDto>? ValidarEliminar(string requestId);
    }

    public sealed class TercerosPlantillaValidacionPermissionService : ITercerosPlantillaValidacionPermissionService
    {
        private const string ModoCrear = "crear";
        private const string ModoEditar = "editar";
        private readonly ICurrentUserService _currentUserService;

        public TercerosPlantillaValidacionPermissionService(ICurrentUserService currentUserService)
        {
            _currentUserService = currentUserService;
        }

        public TerceroPermisosDto ObtenerPermisos()
        {
            return new TerceroPermisosDto
            {
                PuedeAdicionar = TienePermiso(DocuArchiRAClaims.TerceroAdicionar),
                PuedeEditar = TienePermiso(DocuArchiRAClaims.TerceroEditar),
                PuedeEliminar = TienePermiso(DocuArchiRAClaims.TerceroEliminar)
            };
        }

        public AppResponses<TerceroFormularioResponseDto>? ValidarFormulario(
            TerceroFormularioRequestDto request,
            string requestId)
        {
            if (request == null)
            {
                return Error<TerceroFormularioResponseDto>(
                    TercerosPlantillaValidacionErrorCatalog.PermisosValidation,
                    requestId,
                    "request",
                    "Request requerido para validar permisos.");
            }

            var modo = request.Modo?.Trim().ToLowerInvariant();
            return modo switch
            {
                ModoCrear => ValidarPermiso<TerceroFormularioResponseDto>(
                    DocuArchiRAClaims.TerceroAdicionar,
                    requestId),
                ModoEditar => ValidarPermiso<TerceroFormularioResponseDto>(
                    DocuArchiRAClaims.TerceroEditar,
                    requestId),
                _ => null
            };
        }

        public AppResponses<List<TerceroCampoAutocompleteOptionDto>>? ValidarAutocomplete(string requestId)
        {
            return TienePermiso(DocuArchiRAClaims.TerceroAdicionar) ||
                TienePermiso(DocuArchiRAClaims.TerceroEditar) ||
                TienePermiso(DocuArchiRAClaims.TerceroEliminar)
                    ? null
                    : Error<List<TerceroCampoAutocompleteOptionDto>>(
                        TercerosPlantillaValidacionErrorCatalog.PermisosForbidden,
                        requestId,
                        "permission",
                        "Se requiere al menos un permiso de tercero/remitente.");
        }

        public AppResponses<TerceroOperacionResponseDto>? ValidarCrear(string requestId)
        {
            return ValidarPermiso<TerceroOperacionResponseDto>(DocuArchiRAClaims.TerceroAdicionar, requestId);
        }

        public AppResponses<TerceroOperacionResponseDto>? ValidarEditar(string requestId)
        {
            return ValidarPermiso<TerceroOperacionResponseDto>(DocuArchiRAClaims.TerceroEditar, requestId);
        }

        public AppResponses<TerceroOperacionResponseDto>? ValidarEliminar(string requestId)
        {
            return ValidarPermiso<TerceroOperacionResponseDto>(DocuArchiRAClaims.TerceroEliminar, requestId);
        }

        private AppResponses<T>? ValidarPermiso<T>(string permission, string requestId)
        {
            return TienePermiso(permission)
                ? null
                : Error<T>(
                    TercerosPlantillaValidacionErrorCatalog.PermisosForbidden,
                    requestId,
                    "permission",
                    permission);
        }

        private bool TienePermiso(string permission)
        {
            return !string.IsNullOrWhiteSpace(permission) &&
                _currentUserService.HasPermission(permission.Trim());
        }

        private static AppResponses<T> Error<T>(
            string code,
            string requestId,
            string? field = null,
            string? technicalDetail = null)
        {
            return TercerosPlantillaValidacionErrorResponseFactory.Build<T>(
                code,
                requestId,
                field,
                technicalDetail);
        }
    }
}
