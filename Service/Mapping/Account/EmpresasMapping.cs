using AutoMapper;
using MiApp.DTOs.DTOs.Account;
using MiApp.Models.Account;

namespace MiApp.Services.Service.Mapping.Account
{
    public static class EmpresasMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<EmpresaGestionDocumental, ListaEmpresaDTO>()
                .ForMember(
                    d => d.IdEmpresa,
                    o => o.MapFrom(s => s.ID_EMPRESA)
                )
                .ForMember(
                    d => d.RazonSocialEmpresa,
                    o => o.MapFrom(s => s.RAZON_SOCIAL_EMPRESA)
                );
        }
    }
}
