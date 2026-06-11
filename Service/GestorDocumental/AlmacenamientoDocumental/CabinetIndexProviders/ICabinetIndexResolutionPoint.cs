using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface ICabinetIndexResolutionPoint
    {
        Task ResolveAsync(StorageContext context);
    }
}
