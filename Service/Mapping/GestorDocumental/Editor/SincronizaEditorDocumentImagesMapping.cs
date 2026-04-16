using AutoMapper;
using MiApp.DTOs.DTOs.GestorDocumental.Editor;
using MiApp.Services.Service.GestorDocumental.Editor;

namespace MiApp.Services.Service.Mapping.GestorDocumental.Editor
{
    public static class SincronizaEditorDocumentImagesMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<SincronizaEditorDocumentImagesRequestDto, SincronizaEditorDocumentImagesCommand>();
        }
    }
}
