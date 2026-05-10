using System.IO;
using MiApp.DTOs.DTOs.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;
using MiApp.Models.Models.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload;

namespace MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.TemporaryUpload
{
    public interface IStorageUploadPolicy
    {
        string ValidateInitAndNormalizeExtension(StorageUploadInitRequestDto request, int usuarioId, StorageUploadOptions options);
        string? NormalizeExpectedHash(string? hash);
        void ValidateInProgress(StorageTemporaryUploadMetadata metadata);
        void ValidateChunk(StorageTemporaryUploadMetadata metadata, int chunkIndex, int totalChunks, long contentLength, StorageUploadOptions options);
        void ValidateCompletedFileSize(long length, long expectedLength);
        void ValidateCompletedHash(string? expectedHash, string actualHash);
    }
}
