using AutoMapper;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.Models.Models.Radicacion.RelacionCamposRutaWorklflow;

namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class RelacionCamposRutaWorklflowMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<RelacionCamposRutaWorklflow, RelacionCamposRutaWorklflowDto>();
        }
    }
}
