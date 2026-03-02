using AutoMapper;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Models.Models.Radicacion.Tramite;

namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class ListaRadicadosPendientesMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<raradestadosmoduloradicacion, ListaRadicadosPendientesDto>()
                .ForMember(d => d.fecha_registro, o => o.MapFrom(s => s.fecha_registro.ToString("yyyy-MM-dd")))
                .ForMember(d => d.opciones, o => o.MapFrom(_ => (object?)null));
        }
    }
}
