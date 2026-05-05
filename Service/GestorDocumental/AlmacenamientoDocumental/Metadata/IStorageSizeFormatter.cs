namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public interface IStorageSizeFormatter
    {
        string FormatLegacy(long totalBytes);
    }
}
