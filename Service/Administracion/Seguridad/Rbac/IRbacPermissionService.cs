using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

public interface IRbacPermissionService
{
    Task<IReadOnlyList<EffectivePermissionDto>> GetEffectivePermissionsAsync(uint userId, string defaultAlias);
    Task<EffectivePermissionsResolutionDto> ResolveEffectivePermissionsAsync(uint userId, string defaultAlias);
    Task<IReadOnlyList<MenuPermissionRequirementDto>> GetMenuRequirementsAsync(uint menuId, string defaultAlias);
    Task<MenuPermissionResolutionDto> ResolveMenuPermissionsAsync(string defaultAlias);
}

public sealed class RbacPermissionService : IRbacPermissionService
{
    private readonly IRbacPermissionRepository _repository;
    public RbacPermissionService(IRbacPermissionRepository repository) => _repository = repository;
    public Task<IReadOnlyList<EffectivePermissionDto>> GetEffectivePermissionsAsync(uint userId, string defaultAlias) => _repository.GetEffectivePermissionsAsync(userId, defaultAlias);
    public Task<EffectivePermissionsResolutionDto> ResolveEffectivePermissionsAsync(uint userId, string defaultAlias) => _repository.ResolveEffectivePermissionsAsync(userId, defaultAlias);
    public Task<IReadOnlyList<MenuPermissionRequirementDto>> GetMenuRequirementsAsync(uint menuId, string defaultAlias) => _repository.GetMenuRequirementsAsync(menuId, defaultAlias);
    public Task<MenuPermissionResolutionDto> ResolveMenuPermissionsAsync(string defaultAlias) => _repository.ResolveMenuPermissionsAsync(defaultAlias);
}
