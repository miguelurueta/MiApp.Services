using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.CabinetIndexProviders
{
    public interface IStorageCabinetIndexProvider
    {
        string ProviderName { get; }
        string ProviderVersion { get; }
        string SupportedProviderKey { get; }
        Task<StorageCabinetIndexResolution> BuildAsync(CabinetIndexProviderExecutionContext context);
    }
}
