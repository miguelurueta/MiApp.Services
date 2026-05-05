namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStoragePathResolver
    {
        string GetStorageRoot(string nombreGabinete);
        string GetFinalFolder(string nombreGabinete, int disco, int carpeta);
        string ResolveSafePath(string storageRoot, string relativePath);
        string GetTemporaryFilePath(string rutaTemporalId, string archivoTemporalId);
    }
}
