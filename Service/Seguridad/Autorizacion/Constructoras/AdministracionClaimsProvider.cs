using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MiApp.Services.Service.Administracion.Seguridad.Rbac;
using MiApp.Services.Service.Seguridad.Autorizacion.Claims;
using System.Diagnostics;
using System.Security.Claims;

namespace MiApp.Services.Service.Seguridad.Autorizacion.Constructoras;

/// <summary>
/// Provee exclusivamente claims <c>perm</c> de capacidades administrativas
/// resueltas desde el RBAC del servidor.
/// </summary>
public interface IAdministracionClaimsProvider
{
    Task<IReadOnlyCollection<Claim>> BuildAsync(uint remitDestInternoId, string defaultDbAlias);
}

public sealed class AdministracionClaimsProvider : IAdministracionClaimsProvider
{
    private const string SourceUnavailableCode = "RBAC_PERMISSION_SOURCE_UNAVAILABLE";
    private const string InvalidContextCode = "RBAC_PERMISSION_CONTEXT_INVALID";

    private readonly IRbacPermissionService _rbacPermissionService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<AdministracionClaimsProvider> _logger;

    public AdministracionClaimsProvider(
        IRbacPermissionService rbacPermissionService,
        IHttpContextAccessor httpContextAccessor,
        ILogger<AdministracionClaimsProvider> logger)
    {
        _rbacPermissionService = rbacPermissionService;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
    }

    public async Task<IReadOnlyCollection<Claim>> BuildAsync(uint remitDestInternoId, string defaultDbAlias)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var requestId = _httpContextAccessor.HttpContext?.TraceIdentifier ?? "no-request";

        if (remitDestInternoId == 0 || string.IsNullOrWhiteSpace(defaultDbAlias))
        {
            LogFailure(requestId, remitDestInternoId, startedAt, InvalidContextCode, "denied");
            return [];
        }

        try
        {
            var resolution = await _rbacPermissionService
                .ResolveEffectivePermissionsAsync(remitDestInternoId, defaultDbAlias.Trim());

            if (!resolution.SourceAvailable)
            {
                LogFailure(requestId, remitDestInternoId, startedAt, SourceUnavailableCode, "unavailable");
                return [];
            }

            var permissionCodes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var permission in resolution.Permissions)
            {
                var code = permission.Code?.Trim();
                if (IsAdministrativePermission(code))
                {
                    permissionCodes.Add(code!);
                }
            }

            var claims = permissionCodes
                .Select(code => new Claim(DocuArchiClaimTypes.permisos, code))
                .ToList();

            _logger.LogInformation(
                "RBAC administrative claims resolved. RequestId {RequestId} UsuarioId {UsuarioId} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus} PermissionCount {PermissionCount}",
                requestId,
                remitDestInternoId,
                Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
                "NONE",
                "success",
                claims.Count);

            return claims;
        }
        catch
        {
            // No se propaga el detalle: el login conserva claims legacy y el RBAC falla cerrado.
            LogFailure(requestId, remitDestInternoId, startedAt, SourceUnavailableCode, "unavailable");
            return [];
        }
    }

    private static bool IsAdministrativePermission(string? code) =>
        !string.IsNullOrWhiteSpace(code) && code.StartsWith("ADM_", StringComparison.Ordinal);

    private void LogFailure(string requestId, uint remitDestInternoId, long startedAt, string errorCode, string metaStatus) =>
        _logger.LogWarning(
            "RBAC administrative claims were not issued. RequestId {RequestId} UsuarioId {UsuarioId} DurationMs {DurationMs} ErrorCode {ErrorCode} MetaStatus {MetaStatus}",
            requestId,
            remitDestInternoId,
            Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds,
            errorCode,
            metaStatus);
}
