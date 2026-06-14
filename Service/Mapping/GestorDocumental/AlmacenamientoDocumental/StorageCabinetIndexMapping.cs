using AutoMapper;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;

namespace MiApp.Services.Service.Mapping.GestorDocumental.AlmacenamientoDocumental
{
    public static class StorageCabinetIndexMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<CabinetIndexSeedEnvelope, StorageCabinetIndexSeedModel>();
        }
    }
}
