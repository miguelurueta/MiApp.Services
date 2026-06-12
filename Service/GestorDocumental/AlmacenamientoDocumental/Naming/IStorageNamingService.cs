using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.AnexosRespuesta;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Compensation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Core;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.DiskQuota;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Gabinete;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Identity;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.IndiceElectronico;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Naming;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Options;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Preindex;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Validation;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Workflow;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Xml;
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
