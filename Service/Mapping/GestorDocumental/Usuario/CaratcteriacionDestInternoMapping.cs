using AutoMapper;
using MiApp.DTOs.DTOs.GestorDocumental.usuario;
namespace MiApp.Services.Service.Mapping.GestorDocumental.Usuario
{
    public static class CaracterizacionDestInternoMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<RemitenteConArea, UsuarioCaracterizacionDto>();
        }
    }
}
