using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming
{
    public interface IStorageNamingService
    {
        StorageNamingResult Generate(
            long idAlmacen,
            string extension,
            string? segundoNombreOriginal = null);
    }

    public sealed class StorageNamingService : IStorageNamingService
    {
        public StorageNamingResult Generate(
            long idAlmacen,
            string extension,
            string? segundoNombreOriginal = null)
        {
            if (idAlmacen <= 0)
            {
                throw new InvalidOperationException("IdAlmacen inválido");
            }

            if (string.IsNullOrWhiteSpace(extension))
            {
                throw new InvalidOperationException("Extensión requerida para naming");
            }

            var normalizedExtension = extension.StartsWith(".")
                ? extension.ToLowerInvariant()
                : $".{extension.ToLowerInvariant()}";

            var body = idAlmacen.ToString("D8");
            var nombrePrincipal = $"DIG{body}{normalizedExtension}";
            var nombreXml = $"FXL{body}.xml";
            var segundoNombre = string.IsNullOrWhiteSpace(segundoNombreOriginal)
                ? nombrePrincipal
                : segundoNombreOriginal.Trim();

            return new StorageNamingResult
            {
                NombreArchivoPrincipal = nombrePrincipal,
                NombreXml = nombreXml,
                SegundoNombre = segundoNombre
            };
        }
    }
}
