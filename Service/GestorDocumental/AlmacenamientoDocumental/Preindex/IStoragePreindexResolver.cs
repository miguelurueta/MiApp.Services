using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public interface IStoragePreindexResolver
    {
        StoragePreindexFile Resolve(StorageContext context);
    }
}
