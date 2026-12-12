using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Proyecta solo el resultado durable público de una concesión, sin motivo ni identificadores internos.</summary>
public sealed class RbacPermisosPerfilMapping : Profile
{
    /// <summary>Conserva los campos del resultado confirmado; los códigos provienen del comando canónico acreditado.</summary>
    public RbacPermisosPerfilMapping()
    {
        CreateMap<RbacResultadoComando, RbacResultadoPermisoPerfilDto>()
            .ForMember(d => d.PerfilCodigo, o => o.Ignore())
            .ForMember(d => d.PermisoCodigo, o => o.Ignore());
    }
}
