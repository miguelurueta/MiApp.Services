namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStoragePathResolver
    {
        string GetStorageRoot(string nombreGabinete);
        string GetFinalFolder(string nombreGabinete, int disco, int carpeta);
        string GetTemporaryFilePath(string rutaTemporalId, string archivoTemporalId);
    }
}
