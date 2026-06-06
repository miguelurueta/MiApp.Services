using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction.Policy
{
    public static class DeletePermissionCode
    {
        public const string GdEliminaDocumentos = DocuArchiPermissionsGD.GA_ELIMINA_DOCUMENTOS;
        public const string EliminarRegistro = "ELIMINAR_REGISTRO";
        public const string MasterEliminarRegistro = "MASTER_ELIMINAR_REGISTRO";
        public const string FirmaMasterEliminaDocumento = DocuArchiPermissionsGD.FIR_MASTER_ELIMINA_DOCUMENTO;
    }
}
