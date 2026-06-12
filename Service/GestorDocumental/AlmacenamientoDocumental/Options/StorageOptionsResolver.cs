using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Physical;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Metadata;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Inventario;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.Expediente;
using Microsoft.Extensions.Logging;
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
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.SystemOptions;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Options
{
    public sealed class StorageOptionsResolver : IStorageOptionsResolver
    {
        private readonly IStorageSystemOptionsRepository _repository;
        private readonly ILogger<StorageOptionsResolver> _logger;

        public StorageOptionsResolver(
            IStorageSystemOptionsRepository repository,
            ILogger<StorageOptionsResolver> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        public async Task<StorageResolvedOptionsModel> ResolveAsync(string nombreGabinete, string defaultDbAlias)
        {
            if (string.IsNullOrWhiteSpace(nombreGabinete))
            {
                throw new ArgumentException("NombreGabinete requerido", nameof(nombreGabinete));
            }

            if (string.IsNullOrWhiteSpace(defaultDbAlias))
            {
                throw new ArgumentException("DefaultDbAlias requerido", nameof(defaultDbAlias));
            }

            var options = await _repository.GetOptionsAsync(nombreGabinete, defaultDbAlias);
            if (options == null)
            {
                throw new InvalidOperationException($"No se encontraron opciones system1 para gabinete '{nombreGabinete}'");
            }

            var resolved = new StorageResolvedOptionsModel
            {
                NombreGabinete = options.NombreGabinete,
                AplicaInventarioDocumental = options.AplicaInventarioDocumental == 1,
                AplicaTrd = options.AplicaTablaRetencion == 1,
                AplicaUnidadConservacion = options.AplicaUnidadConservacion == 1
            };

            _logger.LogInformation(
                "Opciones legacy resueltas alias={Alias} nombreGabinete={NombreGabinete} inventario={Inventario} trd={Trd} unidad={Unidad}",
                defaultDbAlias,
                nombreGabinete,
                resolved.AplicaInventarioDocumental,
                resolved.AplicaTrd,
                resolved.AplicaUnidadConservacion);

            return resolved;
        }
    }
}
