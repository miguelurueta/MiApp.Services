using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.GabineteMetadata;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Metadata
{
    public sealed class StorageGabineteMetadataProvider : IStorageGabineteMetadataProvider
    {
        private readonly IStorageGabineteMetadataRepository _repository;
        private readonly ILogger<StorageGabineteMetadataProvider> _logger;

        public StorageGabineteMetadataProvider(
            IStorageGabineteMetadataRepository repository,
            ILogger<StorageGabineteMetadataProvider> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<GabineteMetadataResult> GetMetadataAsync(string nombreGabinete, string defaultDbAlias)
        {
            var campos = await _repository.GetFieldsAsync(nombreGabinete, defaultDbAlias);

            _logger.LogInformation(
                "Metadata gabinete consultada alias={Alias} nombreGabinete={NombreGabinete} cantidadCampos={CantidadCampos}",
                defaultDbAlias,
                nombreGabinete,
                campos.Count);

            if (campos == null || campos.Count == 0)
            {
                throw new InvalidOperationException("No existe metadata para gabinete");
            }

            return new GabineteMetadataResult
            {
                Campos = campos.OrderBy(c => c.Orden).ToList()
            };
        }
    }
}
