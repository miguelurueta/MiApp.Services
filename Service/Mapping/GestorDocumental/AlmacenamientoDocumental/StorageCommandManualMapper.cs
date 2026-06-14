using System.Collections.Generic;
using System.Linq;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Input;

namespace MiApp.Services.Service.Mapping.GestorDocumental.AlmacenamientoDocumental
{
    public static class StorageCommandManualMapper
    {
        public static AlmacenarDocumentoCommand MapToCommand(AlmacenarDocumentoRequest request, string requestId)
        {
            return new AlmacenarDocumentoCommand
            {
                NombreGabinete = request.NombreGabinete,
                RutaTemporalId = request.RutaTemporalId,
                NombreDocumento = request.NombreDocumento,
                RequestId = requestId,
                Documentos = request.Documentos,
                CamposIndexacion = request.CamposIndexacion ?? new List<CampoIndexacionDto>(),
                Inventario = request.Inventario,
                Trd = request.Trd,
                Expediente = request.Expediente,
                Workflow = request.Workflow,
                AnexoRespuesta = request.AnexoRespuesta,
                CabinetIndexSeed = request.CabinetIndexSeed,
                StorageDocumentos = request.Documentos.Select(Map).ToList(),
                StorageCamposIndexacion = request.CamposIndexacion?.Select(Map).ToList() ?? new List<StorageIndexFieldInputModel>(),
                StorageInventario = request.Inventario == null ? null : Map(request.Inventario),
                StorageTrd = request.Trd == null ? null : Map(request.Trd),
                StorageExpediente = request.Expediente == null ? null : Map(request.Expediente),
                StorageWorkflow = request.Workflow == null ? null : Map(request.Workflow),
                StorageAnexoRespuesta = request.AnexoRespuesta == null ? null : Map(request.AnexoRespuesta),
                StorageCabinetIndexSeed = request.CabinetIndexSeed == null ? null : Map(request.CabinetIndexSeed),
                FullText = request.FullText,
                NumeroPaginasDeclaradas = request.NumeroPaginasDeclaradas
            };
        }

        private static StorageDocumentInputModel Map(DocumentoEntradaDto dto)
        {
            return new StorageDocumentInputModel
            {
                IdDocumento = dto.IdDocumento,
                ArchivoTemporalId = dto.ArchivoTemporalId,
                NombreOriginal = dto.NombreOriginal,
                Extension = dto.Extension,
                NumeroPaginas = dto.NumeroPaginas
            };
        }

        private static StorageIndexFieldInputModel Map(CampoIndexacionDto dto)
        {
            return new StorageIndexFieldInputModel
            {
                NombreCampo = dto.NombreCampo,
                Valor = dto.Valor,
                EsObligatorio = dto.EsObligatorio
            };
        }

        private static StorageInventoryInputModel Map(InventarioDocumentalDto dto)
        {
            return new StorageInventoryInputModel
            {
                IdUsuarioGestion = dto.IdUsuarioGestion,
                IdEmpresa = dto.IdEmpresa,
                Radicado = dto.Radicado,
                FechaElaboracion = dto.FechaElaboracion,
                SegundoNombreDocumento = dto.SegundoNombreDocumento
            };
        }

        private static StorageTrdInputModel Map(TrdStorageDto dto)
        {
            return new StorageTrdInputModel
            {
                IdArea = dto.IdArea,
                IdSerie = dto.IdSerie,
                IdSubSerie = dto.IdSubSerie,
                IdTipoDocumento = dto.IdTipoDocumento,
                NombreArea = dto.NombreArea,
                NombreSerie = dto.NombreSerie,
                NombreSubSerie = dto.NombreSubSerie,
                NombreTipoDocumento = dto.NombreTipoDocumento
            };
        }

        private static StorageExpedienteInputModel Map(ExpedienteStorageDto dto)
        {
            return new StorageExpedienteInputModel
            {
                IdExpediente = dto.IdExpediente,
                IdTipoExpediente = dto.IdTipoExpediente,
                IdTipoUnidadConservacion = dto.IdTipoUnidadConservacion,
                IdUnidadConservacion = dto.IdUnidadConservacion,
                IdTipoUnidadDocumental = dto.IdTipoUnidadDocumental,
                IdClaseDocumento = dto.IdClaseDocumento,
                NombreExpediente = dto.NombreExpediente,
                ClaseDocumento = dto.ClaseDocumento,
                NombreUnidadConservacion = dto.NombreUnidadConservacion
            };
        }

        private static StorageWorkflowInputModel Map(WorkflowStorageDto dto)
        {
            return new StorageWorkflowInputModel
            {
                IdTareaWorkflow = dto.IdTareaWorkflow,
                IdRutaWorkflow = dto.IdRutaWorkflow
            };
        }

        private static StorageAnexoRespuestaInputModel Map(AnexoRespuestaStorageDto dto)
        {
            return new StorageAnexoRespuestaInputModel
            {
                IdRespuestaRadicado = dto.IdRespuestaRadicado,
                NombreArchivo = dto.NombreArchivo,
                TipoAdjunto = dto.TipoAdjunto,
                Observacion = dto.Observacion
            };
        }

        private static StorageCabinetIndexSeedModel Map(CabinetIndexSeedEnvelope dto)
        {
            return new StorageCabinetIndexSeedModel
            {
                SourceModule = dto.SourceModule,
                ProviderKey = dto.ProviderKey,
                Version = dto.Version,
                Payload = dto.Payload
            };
        }
    }
}
