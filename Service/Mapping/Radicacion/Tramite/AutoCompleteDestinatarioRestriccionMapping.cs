using AutoMapper;
using MiApp.DTOs.DTOs.General;


namespace MiApp.Services.Service.Mapping.Radicacion.Tramite
{
    public static class AutoCompleteDestinatarioRestriccionMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<rowTomSelect, rowTomSelect>()
                .ForMember(d => d.idValue, o => o.MapFrom(s => s.idValue))
                .ForMember(d => d.texValue, o => o.MapFrom(s => s.texValue))
                .ForMember(d => d.textValueDescritipo, o => o.MapFrom(s => s.textValueDescritipo));
        }
    }

}
