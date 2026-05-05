using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public interface IWorkflowStorageLogBuilder
    {
        WorkflowStorageLogBuildResult Build(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath);
    }
}
