using AutoMapper;
using MiApp.DTOs.DTOs.Administracion.Seguridad.Rbac;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Mapea proyecciones; nunca decide identidad, ámbito o autorización.</summary>
public sealed class RbacAdministracionMapping : Profile
{
    /// <summary>Configura únicamente contratos propios de las consultas RBAC.</summary>
    public RbacAdministracionMapping()
    {
        CreateMap<RbacConsultaFila, RbacPerfilDto>();
        CreateMap<RbacConsultaFila, RbacPermisoDto>();
        CreateMap<RbacConsultaFila, RbacMiembroDto>();
        CreateMap<RbacPerfilOrigenModelo, RbacPerfilOrigenDto>();
        CreateMap<RbacConsultaFila, RbacPermisoEfectivoDto>();
        CreateMap<RbacConsultaFila, RbacUsuarioSeleccionDto>();
        CreateMap<RbacConsultaFila, RbacPermisoContextualDto>()
            .ForMember(d => d.Permiso, o => o.MapFrom(s => s))
            .ForMember(d => d.RelacionActiva, o => o.MapFrom(s => s.RelacionContextualActiva))
            .ForMember(d => d.AsignadoEn, o => o.MapFrom(s => s.AsignacionContextualEn));
        CreateMap<RbacConsultaFila, RbacEventoDto>().ForMember(d => d.Id, o => o.MapFrom(s => s.EventoId))
            .ForMember(d => d.FechaUtc, o => o.MapFrom(s => DateTime.SpecifyKind(s.FechaUtc,DateTimeKind.Utc)));
        CreateMap<RbacConsultaFila, RbacPerfilPermisoDto>().ForMember(d => d.Permiso, o => o.MapFrom(s => s));
        CreateMap<RbacConsultaFila, RbacUsuarioPerfilDto>().ForMember(d => d.Perfil, o => o.MapFrom(s => s));
    }
}
