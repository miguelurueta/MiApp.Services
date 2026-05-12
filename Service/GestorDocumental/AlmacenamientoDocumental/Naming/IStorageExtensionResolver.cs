using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Extension;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming
{
    public interface IStorageExtensionResolver
    {
        Task<StorageExtensionClassificationModel> ResolveByExtensionAsync(string extension, string alias);
    }

    public sealed class StorageExtensionResolver : IStorageExtensionResolver
    {
        private readonly IStorageExtensionRepository _repository;

        public StorageExtensionResolver(IStorageExtensionRepository repository)
        {
            _repository = repository;
        }

        public async Task<StorageExtensionClassificationModel> ResolveByExtensionAsync(string extension, string alias)
        {
            var normalizedLookup = NormalizeForLookup(extension);
            var resolved = await _repository.GetByExtensionAsync(normalizedLookup, alias);
            if (resolved == null)
            {
                throw new InvalidOperationException($"No existe mapeo DA_EXTENSION para la extensión '{normalizedLookup}'");
            }

            return new StorageExtensionClassificationModel
            {
                ExtensionNormalizada = NormalizeForFileName(resolved.ExtensionNormalizada),
                EstadoNormal = resolved.EstadoNormal,
                EstadoAdjunto = resolved.EstadoAdjunto,
                EstadoLink = resolved.EstadoLink
            };
        }

        private static string NormalizeForLookup(string extension)
        {
            var value = extension?.Trim() ?? string.Empty;
            if (value.StartsWith("."))
            {
                value = value[1..];
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                throw new InvalidOperationException("Extensión requerida para clasificación técnica");
            }

            return value.ToUpperInvariant();
        }

        private static string NormalizeForFileName(string extension)
        {
            var value = extension?.Trim() ?? string.Empty;
            if (!value.StartsWith("."))
            {
                value = "." + value;
            }

            return value.ToLowerInvariant();
        }
    }
}
