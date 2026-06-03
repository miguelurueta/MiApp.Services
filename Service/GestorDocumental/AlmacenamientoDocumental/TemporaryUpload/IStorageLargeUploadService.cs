using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public interface IStorageLargeUploadService
    {
        Task<StorageUploadInitResult> InitAsync(StorageUploadInitRequestDto request, int usuarioId);
        Task UploadChunkAsync(
            string rutaTemporalId,
            string archivoTemporalId,
            int chunkIndex,
            int totalChunks,
            long contentLength,
            Stream content,
            int usuarioId);
        Task<StorageUploadStatusResult> GetStatusAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId);
        Task CompleteAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId);
        Task CancelAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId);
        Task DeleteCompletedAsync(string rutaTemporalId, string archivoTemporalId, int usuarioId);
        Task EnsureCompletedAsync(string rutaTemporalId, IReadOnlyList<string> archivoTemporalIds, int usuarioId);
    }
}
