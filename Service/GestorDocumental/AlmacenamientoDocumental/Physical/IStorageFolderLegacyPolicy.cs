using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStorageFolderLegacyPolicy
    {
        StorageFolderResult ResolveFolder(string rutaAlmacenamiento, string nombreGabinete, int disco, int numCarpeta);
    }
}
