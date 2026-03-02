using MiApp.DTOs.DTOs.Autenticacion.TestClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.GD;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.RA;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WF;
using MiApp.Services.Service.Seguridad.Autorizacion.Metadata.WFD;


namespace MiApp.Services.Service.Seguridad.Autorizacion.Metadata
{
    public static class PermissionMetadataRegistry
    {
        //GestionDocumentalPermissionMetadata.All()
        public static IReadOnlyCollection<PermissionMetadata> All() =>
          (GestionDocumentalPermissionMetadata.All())
                .Concat(WorkflowPermissionMetadata.All())
                .Concat(WorkflowDiagramadorPermissionMetadata.All())
                .Concat(RadicacionPermissionMetadata.All())
                .ToList();
    }
}
