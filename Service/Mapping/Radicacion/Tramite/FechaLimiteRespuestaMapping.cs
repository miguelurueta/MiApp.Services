using AutoMapper;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Services.Service.Radicacion.Tramite;

namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class FechaLimiteRespuestaMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<FechaLimiteRespuestaModel, FechaLimiteRespuestaDto>();
        }
    }
}
