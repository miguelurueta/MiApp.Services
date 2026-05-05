using System.Globalization;
using System.IO;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical
{
    public sealed class StorageFolderLegacyPolicy : IStorageFolderLegacyPolicy
    {
        public StorageFolderResult ResolveFolder(string rutaAlmacenamiento, string nombreGabinete, int disco, int numCarpeta)
        {
            if (string.IsNullOrWhiteSpace(rutaAlmacenamiento))
            {
                throw new InvalidOperationException("RutaAlmacenamiento requerida");
            }

            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                throw new InvalidOperationException("NombreGabinete requerido");
            }

            if (disco <= 0)
            {
                throw new InvalidOperationException("Disco inválido");
            }

            if (numCarpeta <= 0)
            {
                throw new InvalidOperationException("Carpeta inválida");
            }

            var storageRoot = rutaAlmacenamiento.Trim().Replace('/', Path.DirectorySeparatorChar);
            var rutaGabineteDisco = Path.Combine(storageRoot, $"{nombreGabinete.Trim()}{disco.ToString(CultureInfo.InvariantCulture)}");
            var carpetaLegacy = numCarpeta.ToString("D5", CultureInfo.InvariantCulture);
            var rutaFinal = Path.Combine(rutaGabineteDisco, carpetaLegacy);

            return new StorageFolderResult
            {
                CarpetaLegacy = carpetaLegacy,
                RutaGabineteDisco = rutaGabineteDisco,
                RutaFinal = rutaFinal
            };
        }
    }
}
