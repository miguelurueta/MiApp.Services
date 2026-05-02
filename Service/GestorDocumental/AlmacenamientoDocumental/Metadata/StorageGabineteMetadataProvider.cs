using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public sealed class StorageGabineteMetadataProvider : IStorageGabineteMetadataProvider
    {
        private readonly ILogger<StorageGabineteMetadataProvider> _logger;

        public StorageGabineteMetadataProvider(ILogger<StorageGabineteMetadataProvider> logger)
        {
            _logger = logger;
        }

        public Task<IReadOnlyList<GabineteFieldMetadata>> GetFieldsAsync(string nombreGabinete, string defaultDbAlias)
        {
            _logger.LogInformation(
                "Metadata gabinete resuelta alias={Alias} nombreGabinete={NombreGabinete}",
                defaultDbAlias,
                nombreGabinete);

            // Placeholder controlado para prompt de validacion sin acceso directo a DB en esta fase.
            return Task.FromResult<IReadOnlyList<GabineteFieldMetadata>>(new List<GabineteFieldMetadata>());
        }
    }
}
