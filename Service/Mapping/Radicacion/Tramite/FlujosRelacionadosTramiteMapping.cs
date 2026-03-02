using AutoMapper;
using MiApp.DTOs.DTOs.General;
using MiApp.Repository.Repositorio.Radicador.Tramite;

namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class FlujosRelacionadosTramiteMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<RaRelacionTramiteFlujoWokflow, serviceIlistdrow>()
                .ForMember(d => d.idValue, o => o.MapFrom(s => s.ID_WF_FLUJO_TRABAJO))
                .ForMember(d => d.Value, o => o.MapFrom(s => s.NOMBRE_FLUJO_TRABAJO));
        }
    }
}
