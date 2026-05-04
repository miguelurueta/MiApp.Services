using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.Extension;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Naming
{
    public interface IStorageExtensionResolver
    {
        Task<string> ResolveAsync(int tipoDocumento, string alias);
    }

    public sealed class StorageExtensionResolver : IStorageExtensionResolver
    {
        private readonly IStorageExtensionRepository _repository;

        public StorageExtensionResolver(IStorageExtensionRepository repository)
        {
            _repository = repository;
        }

        public async Task<string> ResolveAsync(int tipoDocumento, string alias)
        {
            var extension = await _repository.GetExtensionAsync(tipoDocumento, alias);
            if (string.IsNullOrWhiteSpace(extension))
            {
                throw new InvalidOperationException($"No se pudo determinar extensión para tipo {tipoDocumento}");
            }

            return extension.StartsWith(".")
                ? extension.ToLowerInvariant()
                : $".{extension.ToLowerInvariant()}";
        }
    }
}
