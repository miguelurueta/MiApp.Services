using AutoMapper;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.Models.Models.Account.Preferencias.Sidebar;

namespace MiApp.Services.Service.Mapping.Account;

/// <summary>Proyección pública de la fila persistida; no expone propietario ni fecha de creación.</summary>
public static class PreferenciaSidebarMapping
{
    /// <summary>Registra los cuatro campos públicos y declara UTC sobre el DATETIME almacenado sin zona.</summary>
    /// <param name="perfil">Perfil existente del contenedor de la aplicación.</param>
    public static void RegistrarMapeoPreferenciaSidebar(Profile perfil)
    {
        perfil.CreateMap<PreferenciaSidebar, PreferenciaSidebarRespuesta>()
            .ForMember(destino => destino.UpdatedAt, opcion => opcion.MapFrom(origen => DateTime.SpecifyKind(origen.UpdatedAt, DateTimeKind.Utc)));
    }
}
