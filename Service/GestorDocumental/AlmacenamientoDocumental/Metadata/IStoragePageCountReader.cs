namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public interface IStoragePageCountReader
    {
        Task<int?> TryReadPageCountAsync(string filePath);
    }
}
