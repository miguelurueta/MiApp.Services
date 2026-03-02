using AutoMapper;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class RelacionTipoRestriccionMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<CDeRelacionEstadoRetriccionD, CDeRelacionEstadoRetriccionDto>();
            // En este caso, el DTO y la entidad son iguales, pero mantenemos el mapping por consistencia
        }
    }
}
