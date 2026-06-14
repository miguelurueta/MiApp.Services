using AutoMapper;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;

namespace MiApp.Services.Service.Mapping.GestorDocumental.AlmacenamientoDocumental
{
    public static class StorageCommandMapping
    {
        public static void Register(Profile profile)
        {
            profile.CreateMap<AlmacenarDocumentoRequest, AlmacenarDocumentoCommand>();
            profile.CreateMap<DocumentoEntradaDto, StorageDocumentInputModel>();
            profile.CreateMap<CampoIndexacionDto, StorageIndexFieldInputModel>();
            profile.CreateMap<InventarioDocumentalDto, StorageInventoryInputModel>();
            profile.CreateMap<TrdStorageDto, StorageTrdInputModel>();
            profile.CreateMap<ExpedienteStorageDto, StorageExpedienteInputModel>();
            profile.CreateMap<WorkflowStorageDto, StorageWorkflowInputModel>();
            profile.CreateMap<AnexoRespuestaStorageDto, StorageAnexoRespuestaInputModel>();
        }
    }
}
