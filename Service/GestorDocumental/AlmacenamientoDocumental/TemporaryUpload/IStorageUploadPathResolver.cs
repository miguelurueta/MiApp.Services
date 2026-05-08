namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public interface IStorageUploadPathResolver
    {
        string GetTempRoot();
        string GetSessionRoot(string rutaTemporalId);
        string GetChunkPath(string rutaTemporalId, int chunkIndex);
        string GetMetadataPath(string rutaTemporalId);
        string GetFinalFilePath(string rutaTemporalId, string archivoTemporalId);
    }
}
