using AutoMapper;
using MiApp.DTOs.DTOs.Radicacion.Configuracion;
using MiApp.Models.Models.Radicacion.Configuracion;

namespace MiApp.Services.Service.Mapping.Radicacion.Configuracion
{
    public static class ConfiguracionPlantillaMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<RaRadConfigPlantillaRadicacion, RaRadConfigPlantillaRadicacionDto>();
        }
    }
}
