using AutoMapper;
using MiApp.DTOs.DTOs.Home.Menu;
using MiApp.Models.Models.Home.Menu;
namespace MiApp.Services.Service.Mapping.Home.Menu
{
    public class RaMenuPrincipalProfile : Profile
    {
        public RaMenuPrincipalProfile()
        {
            // De Entidad a DTO
            CreateMap<RaMenuPrincipal, RaMenuPrincipalDto>();

            // De DTO a Entidad
            CreateMap<RaMenuPrincipalDto, RaMenuPrincipal>();
        }
    }

}
