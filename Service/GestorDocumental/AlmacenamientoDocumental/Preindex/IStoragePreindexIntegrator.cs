using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Preindex
{
    public interface IStoragePreindexIntegrator
    {
        void Integrate(StorageContext context, StoragePreindexResult preindex);
    }
}
