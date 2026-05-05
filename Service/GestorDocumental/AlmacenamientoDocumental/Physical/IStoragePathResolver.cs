namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public interface IStoragePathResolver
    {
        string ResolveSafePath(string storageRoot, string relativePath);
        string GetTemporaryFilePath(string rutaTemporalId, string archivoTemporalId);
    }
}
