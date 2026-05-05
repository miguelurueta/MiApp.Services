using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Options
{
    public interface IStorageOptionsResolver
    {
        Task<StorageResolvedOptionsModel> ResolveAsync(string nombreGabinete, string defaultDbAlias);
    }
}
