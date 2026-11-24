using AutoMapper;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.Mapping.GestorDocumental.TipologiasDocumentales;

/// <summary>Proyecta exclusivamente valores comprobados; deja fuera material operativo y causas privadas.</summary>
public static class ActualizacionTipologiaMapping
{
    /// <summary>Registra los dos mapas del resultado persistido al contrato HTTP aprobado.</summary>
    /// <param name="perfil">Perfil existente del módulo, sin modificar mapas de almacenamiento.</param>
    public static void RegistrarMapeoActualizacionTipologia(Profile perfil)
    {
        perfil.CreateMap<ClasificacionActualizacionTipologia, ClasificacionTipologiaDocumentalDto>(MemberList.Destination);
        perfil.CreateMap<ResultadoCoordinacionTipologia, ActualizarTipologiaDocumentalResponseDto>(MemberList.Destination);
    }
}
