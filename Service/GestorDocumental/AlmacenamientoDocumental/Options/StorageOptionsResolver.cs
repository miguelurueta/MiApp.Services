using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Options
{
    public sealed class StorageOptionsResolver : IStorageOptionsResolver
    {
        private readonly ILogger<StorageOptionsResolver> _logger;

        public StorageOptionsResolver(ILogger<StorageOptionsResolver> logger)
        {
            _logger = logger;
        }

        public Task<StorageOptionsModel> ResolveAsync(string nombreGabinete, string defaultDbAlias)
        {
            _logger.LogInformation(
                "Opciones gabinete resueltas alias={Alias} nombreGabinete={NombreGabinete}",
                defaultDbAlias,
                nombreGabinete);

            // Default seguro: sin exigir reglas legacy adicionales hasta conectar resolver real.
            return Task.FromResult(new StorageOptionsModel());
        }
    }
}
