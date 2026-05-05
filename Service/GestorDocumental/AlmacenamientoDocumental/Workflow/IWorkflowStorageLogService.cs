using System.Data;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Workflow
{
    public interface IWorkflowStorageLogService
    {
        Task ExecuteAsync(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming,
            StoragePhysicalPathModel physicalPath,
            IDbConnection connection,
            IDbTransaction transaction);
    }
}
