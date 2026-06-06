using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Errors;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy
{
    public static class DeleteRestrictionCode
    {
        public const string DeleteNotFound = DeleteErrorCatalog.NotFound;
        public const string DeleteAlreadyRemoved = DeleteErrorCatalog.AlreadyRemoved;
        public const string SharedActive = DeleteErrorCatalog.SharedActive;
        public const string ProductionRadicadoActive = DeleteErrorCatalog.ProductionRadicadoActive;
        public const string ForbiddenOwner = DeleteErrorCatalog.ForbiddenOwner;
        public const string WorkflowBlocked = DeleteErrorCatalog.WorkflowBlocked;
        public const string RadicadoInventoryBlocked = DeleteErrorCatalog.RadicadoInventoryBlocked;
        public const string ExpedienteBlocked = DeleteErrorCatalog.ExpedienteBlocked;
        public const string SignedDocumentBlocked = DeleteErrorCatalog.SignedDocumentBlocked;
        public const string SignedVersionsBlocked = DeleteErrorCatalog.SignedVersionsBlocked;
        public const string SnapshotInconsistent = DeleteErrorCatalog.SnapshotInconsistent;
        public const string DbInconsistentState = DeleteErrorCatalog.DbInconsistentState;
    }
}
