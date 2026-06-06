using System;
using System.Collections.Generic;
using System.Linq;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Errors
{
    public static class DeleteErrorCatalog
    {
        private const int Status400BadRequest = 400;
        private const int Status403Forbidden = 403;
        private const int Status404NotFound = 404;
        private const int Status409Conflict = 409;
        private const int Status500InternalServerError = 500;

        public const string RuntimeInvalid = "DELETE_RUNTIME_INVALID";
        public const string FeatureDisabled = "DELETE_FEATURE_DISABLED";
        public const string NotFound = "DELETE_NOT_FOUND";
        public const string ForbiddenOwner = "DELETE_FORBIDDEN_OWNER";
        public const string WorkflowBlocked = "DELETE_WORKFLOW_BLOCKED";
        public const string RadicadoInventoryBlocked = "DELETE_RADICADO_INVENTORY_BLOCKED";
        public const string AlreadyRemoved = "DELETE_ALREADY_REMOVED";
        public const string DbLockFailed = "DELETE_DB_LOCK_FAILED";
        public const string DbConcurrencyConflict = "DELETE_DB_CONCURRENCY_CONFLICT";
        public const string DbInconsistentState = "DELETE_DB_INCONSISTENT_STATE";
        public const string DbMutationFailed = "DELETE_DB_MUTATION_FAILED";
        public const string DbRollbackFailed = "DELETE_DB_ROLLBACK_FAILED";
        public const string CompensationExecuted = "DELETE_COMPENSATION_EXECUTED";
        public const string CompensationFailed = "DELETE_COMPENSATION_FAILED";
        public const string PhysicalPathInvalid = "DELETE_PHYSICAL_PATH_INVALID";
        public const string PhysicalFailed = "DELETE_PHYSICAL_FAILED";
        public const string Unexpected = "DEL-INT-UNEXPECTED";

        public const string SharedActive = "DEL-BIZ-SHARED-ACTIVE";
        public const string ProductionRadicadoActive = "DEL-BIZ-PRODUCTION-RADICADO-ACTIVE";
        public const string RuleExecutionFailed = "DELETE_RULE_EXECUTION_FAILED";
        public const string ExpedienteBlocked = "DELETE_EXPEDIENTE_BLOCKED";
        public const string SignedDocumentBlocked = "DELETE_SIGNED_DOCUMENT_BLOCKED";
        public const string SignedVersionsBlocked = "DELETE_SIGNED_VERSIONS_BLOCKED";
        public const string SnapshotInconsistent = "DELETE_SNAPSHOT_INCONSISTENT";
        public const string PhysicalInvalidReport = "DELETE_PHYSICAL_INVALID_REPORT";
        public const string PhysicalSkippedDbNotCommitted = "DELETE_PHYSICAL_SKIPPED_DB_NOT_COMMITTED";
        public const string FsPhysicalPartial = "DEL-FS-PHYSICAL-PARTIAL";
        public const string FsCompensationPersisted = "DEL-FS-COMPENSATION-PERSISTED";
        public const string FsCompensationFailed = "DEL-FS-COMPENSATION-FAILED";
        public const string FsXmlIndexReconcile = "DEL-FS-XML-INDEX-RECONCILE";
        public const string PhysicalOkMissing = "DELETE_PHYSICAL_OK_MISSING";
        public const string ResponseAttachmentNotFound = "DELETE_RESPONSE_ATTACHMENT_NOT_FOUND";
        public const string ResponseAttachmentDuplicated = "DELETE_RESPONSE_ATTACHMENT_DUPLICATED";
        public const string ResponseAttachmentCleanupFailed = "DELETE_RESPONSE_ATTACHMENT_CLEANUP_FAILED";
        public const string ResponseAttachmentInconsistent = "DELETE_RESPONSE_ATTACHMENT_INCONSISTENT";

        private static readonly IReadOnlyDictionary<string, DeleteErrorDescriptor> Descriptors =
            new[]
            {
                D(RuntimeInvalid, "Validation", "runtime", "Delete request/context is invalid", "Solicitud de eliminacion invalida", "Parametros, claims o contexto delete invalidos.", "Corregir parametros, claims o contexto antes de reintentar.", Status400BadRequest, "validation"),
                D(FeatureDisabled, "FeatureFlag", "feature", "Delete feature is disabled", "La funcionalidad de eliminacion no esta disponible actualmente", "Feature flag DELETE_STORAGE_ENGINE_V2 deshabilitado.", "Habilitar la bandera o usar la ruta operacional definida.", Status400BadRequest, "feature_disabled"),
                D(NotFound, "Business", "idAlmacen", "Delete document was not found", "No se encontro el documento solicitado", "El documento no existe o no se pudo resolver en el gabinete.", "Validar idAlmacen y nombreGabinete.", Status404NotFound, "not_found"),
                D(ForbiddenOwner, "Security", "usuarioid", "Delete forbidden by ownership or permission", "No tiene permisos para eliminar este documento", "Usuario sin permiso, ownership o permiso de gabinete.", "Validar permisos, propietario o permiso master.", Status403Forbidden, "forbidden"),
                D(WorkflowBlocked, "Business", "workflow", "Delete blocked by active workflow", "No se puede eliminar el documento porque tiene un workflow activo.", "Documento relacionado con workflow activo o principal sin sustituto.", "Gestionar desde Workflow o configurar sustituto valido.", Status409Conflict, "business"),
                D(RadicadoInventoryBlocked, "Business", "idAlmacen", "Delete blocked by inventory radicado", "No se puede eliminar el documento porque esta asociado a un radicado de inventario", "Documento de produccion asociado a inventario con radicado.", "Resolver cierre funcional de inventario/radicado.", Status409Conflict, "business"),
                D(AlreadyRemoved, "Business", "idAlmacen", "Delete document was already removed", "El documento ya fue eliminado previamente", "El documento ya esta marcado con operacion de eliminacion.", "Refrescar consulta y evitar repetir la eliminacion.", Status409Conflict, "business"),
                D(DbLockFailed, "Infrastructure", "db", "Delete database lock failed", "No fue posible bloquear el documento para eliminacion", "No se obtuvo lock transaccional.", "Reintentar o revisar concurrencia.", Status409Conflict, "business"),
                D(DbConcurrencyConflict, "Infrastructure", "db", "Delete database concurrency conflict", "No fue posible completar la eliminacion por concurrencia", "Filas afectadas inesperadas durante la transaccion.", "Revisar concurrencia y reintentar.", Status409Conflict, "business"),
                D(DbInconsistentState, "Infrastructure", "db", "Delete database state is inconsistent", "La eliminacion requiere revision tecnica", "Estado de base de datos inconsistente para eliminar.", "Revisar integridad de datos por requestId.", Status409Conflict, "business"),
                D(DbMutationFailed, "Infrastructure", "db", "Delete database mutation failed", "No fue posible completar la eliminacion documental", "Fallo una mutacion transaccional de base de datos.", "Revisar logs por requestId.", Status500InternalServerError, "error"),
                D(DbRollbackFailed, "Infrastructure", "db", "Delete database rollback failed", "La eliminacion requiere revision tecnica", "Fallo rollback transaccional.", "Escalar a soporte con requestId.", Status500InternalServerError, "error"),
                D(CompensationExecuted, "Infrastructure", "compensation", "Delete compensation was executed", "La eliminacion quedo en revision tecnica", "Se ejecuto compensacion tras falla parcial.", "Revisar evidencia de compensacion.", Status409Conflict, "business"),
                D(CompensationFailed, "Infrastructure", "compensation", "Delete compensation failed", "La eliminacion requiere revision tecnica manual", "Fallo la compensacion posterior a error.", "Escalar a soporte tecnico.", Status500InternalServerError, "error"),
                D(PhysicalPathInvalid, "Infrastructure", "filesystem", "Delete physical path is invalid", "La eliminacion requiere revision tecnica", "Ruta fisica invalida o insegura.", "Revisar configuracion de almacenamiento.", Status409Conflict, "business"),
                D(PhysicalFailed, "Infrastructure", "filesystem", "Delete physical phase failed", "No fue posible eliminar fisicamente el documento", "Fallo fase fisica de eliminacion.", "Revisar logs, permisos y rutas por requestId.", Status500InternalServerError, "error"),
                D(SharedActive, "Business", "shared", "Delete blocked by active shared relation", "El documento tiene relaciones compartidas activas", "Documento compartido activo.", "Retirar relacion compartida antes de eliminar.", Status409Conflict, "business"),
                D(ProductionRadicadoActive, "Business", "produccion", "Delete blocked by production radicado relation", "El documento tiene relacion activa con produccion y radicado", "Documento en produccion con radicado activo.", "Resolver relacion de produccion/radicado.", Status409Conflict, "business"),
                D(RuleExecutionFailed, "Exception", "delete", "Delete restriction rule failed", "No fue posible validar las reglas de eliminacion", "Una regla de restriccion lanzo excepcion.", "Revisar dependencia/regla por requestId.", Status500InternalServerError, "error"),
                D(ExpedienteBlocked, "Business", "idAlmacen", "Delete blocked by expediente state", "Documento asociado a expediente cerrado o inactivo", "Expediente asociado no permite eliminacion.", "Gestionar estado del expediente.", Status409Conflict, "business"),
                D(SignedDocumentBlocked, "Business", "idAlmacen", "Delete blocked by signed document", "Documento firmado electronicamente", "Documento firmado sin permiso master de eliminacion.", "Validar permiso master o flujo de firma.", Status409Conflict, "business"),
                D(SignedVersionsBlocked, "Business", "idAlmacen", "Delete blocked by signed versions", "El documento tiene versiones firmadas", "Versiones firmadas sin permiso master.", "Validar permiso master o flujo de firma.", Status409Conflict, "business"),
                D(SnapshotInconsistent, "Infrastructure", "snapshot", "Delete snapshot is inconsistent", "El documento no tiene informacion suficiente para eliminarse", "Snapshot sin gabinete, disco, carpeta o paginas validas.", "Revisar metadata del documento.", Status409Conflict, "business"),
                D(PhysicalInvalidReport, "Infrastructure", "filesystem", "Delete physical report is invalid", "La eliminacion requiere revision tecnica", "Reporte fisico inconsistente.", "Revisar evidencia de fase fisica.", Status409Conflict, "business"),
                D(PhysicalSkippedDbNotCommitted, "Infrastructure", "filesystem", "Delete physical phase skipped because database was not committed", "No se ejecuto fase fisica porque la base de datos no confirmo la eliminacion", "DB no confirmo commit.", "Revisar fase transaccional.", Status409Conflict, "business"),
                D(FsPhysicalPartial, "Infrastructure", "filesystem", "Delete physical phase was partial", "La eliminacion fisica fue parcial y requiere revision", "Eliminacion fisica parcial.", "Reconciliar archivos y metadata.", Status409Conflict, "business"),
                D(FsCompensationPersisted, "Infrastructure", "compensation", "Delete filesystem compensation was persisted", "La eliminacion quedo en revision tecnica", "Compensacion fisica persistida.", "Revisar compensacion por requestId.", Status409Conflict, "business"),
                D(FsCompensationFailed, "Infrastructure", "compensation", "Delete filesystem compensation failed", "La compensacion fisica fallo", "Fallo compensacion fisica.", "Escalar soporte tecnico.", Status500InternalServerError, "error"),
                D(FsXmlIndexReconcile, "Infrastructure", "xml", "Delete XML index requires reconciliation", "El indice XML requiere reconciliacion", "Indice XML no quedo consistente.", "Reconciliar indice XML.", Status409Conflict, "business"),
                D(PhysicalOkMissing, "Infrastructure", "filesystem", "Delete physical phase completed with tolerated missing files", "La eliminacion fisica se completo con archivos ausentes tolerados", "Archivos fisicos ya no existian.", "Registrar evidencia y continuar.", Status409Conflict, "business"),
                D(ResponseAttachmentNotFound, "Business", "responseAttachment", "Delete response attachment relation was not found", "No se encontro el anexo respuesta relacionado", "No existe relacion de anexo respuesta esperada.", "Validar relacion funcional.", Status404NotFound, "not_found"),
                D(ResponseAttachmentDuplicated, "Business", "responseAttachment", "Delete response attachment relation is duplicated", "Existe mas de una relacion de anexo respuesta para el documento", "Relacion de anexo respuesta duplicada.", "Corregir duplicidad funcional.", Status409Conflict, "business"),
                D(ResponseAttachmentCleanupFailed, "Infrastructure", "responseAttachment", "Delete response attachment cleanup failed", "No fue posible limpiar anexos de respuesta relacionados", "Fallo limpieza de anexos respuesta.", "Revisar logs por requestId.", Status500InternalServerError, "error"),
                D(ResponseAttachmentInconsistent, "Infrastructure", "responseAttachment", "Delete response attachment relation is inconsistent", "Existe una relacion de anexo respuesta inconsistente", "Relacion de anexo respuesta inconsistente.", "Revisar integridad funcional.", Status409Conflict, "business"),
                D(Unexpected, "Exception", "delete", "Unexpected delete error", "Ocurrio un error inesperado durante la eliminacion del documento", "Excepcion no controlada o codigo no catalogado.", "Revisar logs por requestId.", Status500InternalServerError, "error")
            }.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyCollection<DeleteErrorDescriptor> All => Descriptors.Values.ToArray();

        public static DeleteErrorDescriptor Resolve(string? code)
        {
            if (!string.IsNullOrWhiteSpace(code) && Descriptors.TryGetValue(code.Trim(), out var descriptor))
            {
                return descriptor;
            }

            return Descriptors[Unexpected];
        }

        public static int ResolveHttpStatus(string? code)
        {
            return Resolve(code).HttpStatus;
        }

        private static DeleteErrorDescriptor D(
            string code,
            string type,
            string phase,
            string technicalMessage,
            string userMessage,
            string probableCause,
            string suggestedAction,
            int httpStatus,
            string metaStatus)
        {
            return new DeleteErrorDescriptor
            {
                Code = code,
                Type = type,
                Phase = phase,
                TechnicalMessage = technicalMessage,
                UserMessage = userMessage,
                ProbableCause = probableCause,
                SuggestedAction = suggestedAction,
                HttpStatus = httpStatus,
                MetaStatus = metaStatus
            };
        }
    }
}
