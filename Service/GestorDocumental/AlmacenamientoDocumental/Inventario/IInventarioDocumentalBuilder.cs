using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Inventario
{
    public interface IInventarioDocumentalBuilder
    {
        InventarioDocumentalBuildResult Build(
            StorageContext context,
            StorageIdentityModel identity,
            StorageNamingResult naming);
    }
}

