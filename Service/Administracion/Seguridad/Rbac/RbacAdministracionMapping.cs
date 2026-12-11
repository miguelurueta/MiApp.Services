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
        CreateMap<RbacPerfilGestion,RbacPerfilDto>()
            .ForMember(d=>d.PermisosVinculados,o=>o.Ignore()).ForMember(d=>d.PermisosActivos,o=>o.Ignore())
            .ForMember(d=>d.UsuariosVinculados,o=>o.Ignore()).ForMember(d=>d.UsuariosActivos,o=>o.Ignore());
        CreateMap<RbacImpactoGestion, RbacImpactoGestionDto>();
        CreateMap<RbacComandoConfirmado,RbacResultadoGestionDto>()
            .ForMember(d=>d.CambioAplicado,o=>o.MapFrom(s=>s.Resultado.CambioAplicado))
            .ForMember(d=>d.EstadoAnterior,o=>o.MapFrom(s=>s.Resultado.EstadoAnterior))
            .ForMember(d=>d.EstadoActual,o=>o.MapFrom(s=>s.Resultado.EstadoActual))
            .ForMember(d=>d.UsuariosAfectados,o=>o.MapFrom(s=>s.Resultado.UsuariosAfectados))
            .ForMember(d=>d.RequiereNuevoLogin,o=>o.MapFrom(s=>s.Resultado.RequiereNuevoLogin));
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
