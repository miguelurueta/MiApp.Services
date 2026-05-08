using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public sealed class StorageUploadSessionStore : IStorageUploadSessionStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = false
        };

        private readonly IStorageUploadPathResolver _pathResolver;

        public StorageUploadSessionStore(IStorageUploadPathResolver pathResolver)
        {
            _pathResolver = pathResolver;
        }

        public async Task CreateAsync(StorageTemporaryUploadMetadata metadata)
        {
            var sessionRoot = _pathResolver.GetSessionRoot(metadata.RutaTemporalId);
            Directory.CreateDirectory(sessionRoot);
            Directory.CreateDirectory(Path.Combine(sessionRoot, "chunks"));
            await SaveAsync(metadata);
        }

        public async Task<StorageTemporaryUploadMetadata?> GetAsync(string rutaTemporalId, string archivoTemporalId)
        {
            var metadataPath = _pathResolver.GetMetadataPath(rutaTemporalId);
            if (!File.Exists(metadataPath))
            {
                return null;
            }

            await using var stream = File.OpenRead(metadataPath);
            var metadata = await JsonSerializer.DeserializeAsync<StorageTemporaryUploadMetadata>(stream, JsonOptions);
            if (metadata == null)
            {
                return null;
            }

            if (!string.Equals(metadata.ArchivoTemporalId, archivoTemporalId, System.StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return metadata;
        }

        public async Task SaveAsync(StorageTemporaryUploadMetadata metadata)
        {
            var metadataPath = _pathResolver.GetMetadataPath(metadata.RutaTemporalId);
            var tempPath = metadataPath + ".tmp";

            await using (var stream = File.Create(tempPath))
            {
                await JsonSerializer.SerializeAsync(stream, metadata, JsonOptions);
            }

            File.Copy(tempPath, metadataPath, true);
            File.Delete(tempPath);
        }

        public Task DeleteAsync(string rutaTemporalId)
        {
            var sessionRoot = _pathResolver.GetSessionRoot(rutaTemporalId);
            if (Directory.Exists(sessionRoot))
            {
                Directory.Delete(sessionRoot, true);
            }

            return Task.CompletedTask;
        }
    }
}
