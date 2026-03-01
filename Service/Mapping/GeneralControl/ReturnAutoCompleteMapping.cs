using AutoMapper;
using MiApp.DTOs.DTOs.General;
using System;
using System.Collections.Generic;
using System.Text;

namespace MiApp.Services.Service.Mapping.GeneralControl
{
    public static class ReturnAutoCompleteMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<ReturnAutoComplete, ReturnAutoComplete>()
                .ForMember(d => d.idValue, o => o.MapFrom(s => s.idValue))
                .ForMember(d => d.texValue, o => o.MapFrom(s => s.texValue));
        }
    }
}
