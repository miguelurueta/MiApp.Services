using System;
using System.Collections.Generic;
using System.Linq;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors
{
    public static class StorageAnexoRespuestaErrorCatalog
    {
        public const string Invalid = "STORAGE_ANEXO_RESPUESTA_INVALID";
        public const string NotFound = "STORAGE_ANEXO_RESPUESTA_NOT_FOUND";
        public const string Inactive = "STORAGE_ANEXO_RESPUESTA_INACTIVE";
        public const string Duplicated = "STORAGE_ANEXO_RESPUESTA_DUPLICATED";
        public const string InsertFailed = "STORAGE_ANEXO_RESPUESTA_INSERT_FAILED";
        public const string FkInvalid = "STORAGE_ANEXO_RESPUESTA_FK_INVALID";
        public const string TransactionFailed = "STORAGE_ANEXO_RESPUESTA_TRANSACTION_FAILED";
        public const string Unexpected = "STORAGE_ANEXO_RESPUESTA_UNEXPECTED";
        public const string DeleteResponseAttachmentNotFound = "DELETE_RESPONSE_ATTACHMENT_NOT_FOUND";
        public const string DeleteResponseAttachmentInconsistent = "DELETE_RESPONSE_ATTACHMENT_INCONSISTENT";
        public const string DeleteResponseAttachmentDuplicated = "DELETE_RESPONSE_ATTACHMENT_DUPLICATED";
        public const string DeleteResponseAttachmentCleanupFailed = "DELETE_RESPONSE_ATTACHMENT_CLEANUP_FAILED";

        private static readonly IReadOnlyDictionary<string, StorageAnexoRespuestaErrorDescriptor> Descriptors =
            new[]
            {
                D(Invalid, "Validation", "Anexo response storage payload is invalid", "La relacion de anexo de respuesta no cumple las validaciones requeridas", 400, "validation", "Corregir identificador de respuesta, gabinete, id de almacenamiento o nombre de archivo."),
                D(NotFound, "Business", "Parent response-radicado was not found", "No se encontro la respuesta asociada al anexo", 404, "business", "Validar que la respuesta exista antes de almacenar el anexo."),
                D(Inactive, "Business", "No se puede subir el anexo porque la respuesta asociada no permite anexos", "No se puede subir el anexo porque la respuesta asociada no permite anexos", 409, "business", "Verificar que la respuesta asociada este activa antes de adjuntar documentos."),
                D(Duplicated, "Business", "Anexo response relation already exists", "El documento ya esta asociado como anexo de esta respuesta", 409, "business", "Evitar reenviar la misma relacion o consultar los anexos existentes."),
                D(InsertFailed, "Infrastructure", "Anexo response relation insert failed", "No fue posible registrar el anexo de respuesta", 500, "error", "Revisar logs por requestId y reintentar si la condicion fue transitoria."),
                D(FkInvalid, "Business", "Anexo response relation failed foreign-key validation", "La respuesta asociada al anexo no es valida", 409, "business", "Validar que el identificador de respuesta corresponda a un registro vigente."),
                D(TransactionFailed, "Infrastructure", "Anexo response storage transaction failed", "No fue posible completar el almacenamiento del anexo de respuesta", 500, "error", "Revisar rollback y logs transaccionales por requestId."),
                D(Unexpected, "Error", "Unexpected anexo response storage error", "Ocurrio un error inesperado registrando el anexo de respuesta", 500, "error", "Escalar a soporte tecnico con el requestId."),
                D(DeleteResponseAttachmentNotFound, "Business", "No response attachment relation exists for deleted document", "No existian anexos de respuesta asociados al documento eliminado", 200, "warning", "Continuar eliminacion; validar trazabilidad si se esperaba una relacion."),
                D(DeleteResponseAttachmentInconsistent, "Business", "Response attachment relation is inconsistent with deleted document", "La relacion de anexo de respuesta no es consistente con el documento eliminado", 409, "business", "Revisar integridad de ra_anexos_respuesta antes de reintentar."),
                D(DeleteResponseAttachmentDuplicated, "Business", "Multiple response attachment relations found for deleted document", "Se encontraron multiples relaciones de anexo de respuesta para el documento eliminado", 200, "warning", "Auditar duplicidad; la eliminacion debe limpiar todas las relaciones coincidentes."),
                D(DeleteResponseAttachmentCleanupFailed, "Infrastructure", "Response attachment cleanup failed during delete transaction", "No fue posible limpiar los anexos de respuesta del documento eliminado", 500, "error", "Revisar rollback y logs transaccionales por requestId.")
            }.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyCollection<StorageAnexoRespuestaErrorDescriptor> All => Descriptors.Values.ToArray();

        public static StorageAnexoRespuestaErrorDescriptor Resolve(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code.Trim(), out var descriptor))
            {
                return descriptor;
            }

            return Descriptors[Unexpected];
        }

        private static StorageAnexoRespuestaErrorDescriptor D(
            string code,
            string type,
            string technicalMessage,
            string userMessage,
            int httpStatus,
            string metaStatus,
            string suggestedAction)
        {
            return new StorageAnexoRespuestaErrorDescriptor
            {
                Code = code,
                Type = type,
                TechnicalMessage = technicalMessage,
                UserMessage = userMessage,
                HttpStatus = httpStatus,
                MetaStatus = metaStatus,
                SuggestedAction = suggestedAction
            };
        }
    }
}
