namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public sealed class StorageSizeFormatter : IStorageSizeFormatter
    {
        public string FormatLegacy(long totalBytes)
        {
            if (totalBytes < 0)
            {
                throw new InvalidOperationException("Tamaño inválido");
            }

            var kb = totalBytes / 1024d;
            if (kb > 1024d)
            {
                var mb = kb / 1024d;
                return $"{Math.Round(mb, 2)} Mb";
            }

            return $"{Math.Round(kb, 2)} Kb";
        }
    }
}
