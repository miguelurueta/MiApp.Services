using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.GestorDocumental.AlmacenamientoDocumental.StorageRoute;
using MiApp.Services.Service.DocumentProcessing.Core;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Physical;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

public interface IStorageProcessingFileSourceResolver
{
    /// <summary>Resuelve el archivo admitido, comprueba su hash y prepara una copia compartida con extensión acreditada por firma cuando el sufijo es numérico.</summary>
    /// <param name="claim">Reserva con identidad, política y snapshot del conjunto.</param>
    /// <param name="file">Archivo concreto del manifiesto, incluido acompañante de cuatro o cinco dígitos.</param>
    /// <param name="token">Cancelación de lectura, verificación y copia.</param>
    /// <returns>Fuente acreditada para el procesador existente, sin modificar originales ni sobrescribir caché divergente.</returns>
    /// <remarks>ResolveAsync conserva el contrato IStorageProcessingFileSourceResolver.</remarks>
    Task<DocumentProcessingSourceResolution> ResolveAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file, CancellationToken token = default);
    Task VerifySetAsync(StorageProcessingClaim claim, CancellationToken token = default);
}

/// <summary>Resuelve fuentes del manifiesto con comprobación física y copia compartida verificada.</summary>
/// <param name="routes">Rutas actuales de almacenamiento acreditadas por gabinete y alias.</param>
/// <param name="paths">Resolutor que mantiene las rutas dentro de la raíz autorizada.</param>
public sealed class StorageProcessingFileSourceResolver(IStorageRouteRepository routes, IStoragePathResolver paths) : IStorageProcessingFileSourceResolver
{
    private static StorageProcessingAdmissionSnapshot Snapshot(StorageProcessingClaim claim)
    {
        var snapshot = JsonSerializer.Deserialize<StorageProcessingAdmissionSnapshot>(claim.Intent.PolicySnapshot)
            ?? throw new StorageProcessingException("STORAGE_PROCESSING_RECOVERY_PLAN_INVALID");
        StorageProcessingPhysicalManifest.Validate(snapshot);
        if (StorageProcessingManifestVersion.Compute(snapshot.Files).Content.Digest != claim.Intent.ContentVersion)
            throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_CHANGED");
        return snapshot;
    }

    private async Task<string> Root(StorageProcessingClaim claim)
    {
        var route = await routes.GetRouteAsync(claim.Identity.Cabinet, claim.Identity.Scope.Alias);
        if (route is null || string.IsNullOrWhiteSpace(route.RutaAlmacenamiento))
            throw new StorageProcessingException("STORAGE_PROCESSING_ROUTE_REQUIRED");
        return route.RutaAlmacenamiento;
    }

    public async Task VerifySetAsync(StorageProcessingClaim claim, CancellationToken token = default) =>
        _ = await StorageProcessingPhysicalManifest.VerifyAsync(Snapshot(claim), await Root(claim), paths, token);

    /// <summary>Resuelve el archivo admitido, comprueba su hash y prepara una copia compartida con extensión acreditada por firma cuando el sufijo es numérico.</summary>
    /// <param name="claim">Reserva con identidad, política y snapshot del conjunto.</param>
    /// <param name="file">Archivo concreto del manifiesto, incluido acompañante de cuatro o cinco dígitos.</param>
    /// <param name="token">Cancelación de lectura, verificación y copia.</param>
    /// <returns>Fuente acreditada para el procesador existente, sin modificar originales ni sobrescribir caché divergente.</returns>
    /// <remarks>ResolveAsync conserva el contrato IStorageProcessingFileSourceResolver.</remarks>
    public async Task<DocumentProcessingSourceResolution> ResolveAsync(StorageProcessingClaim claim, StorageProcessingManifestFile file, CancellationToken token = default)
    {
        var snapshot = Snapshot(claim);
        var expected = snapshot.Files.SingleOrDefault(x => x.Ordinal == file.Ordinal && x.LogicalFileId == file.LogicalFileId);
        if (expected is null || expected.FileHash != file.FileHash || expected.SizeBytes != file.SizeBytes)
            throw new StorageProcessingException("STORAGE_PROCESSING_FILE_IDENTITY_INVALID");
        if (claim.Policy.MaxBytes.HasValue && file.SizeBytes > claim.Policy.MaxBytes.Value)
            throw new StorageProcessingException("STORAGE_PROCESSING_FILE_LIMIT");
        var root = await Root(claim);
        var input = paths.ResolveSafePath(root, snapshot.RelativeDirectory + "/" + file.LogicalFileId);
        RequireNoReparse(root, input);
        var described = await StorageProcessingAdmissionService.Describe(file.Ordinal, file.LogicalFileId, input, token);
        if (described != expected) throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_CHANGED");
        var extension = Path.GetExtension(file.LogicalFileId).TrimStart('.').ToLowerInvariant();
        var numbered = StorageProcessingPhysicalManifest.EsArchivoAcompananteNumerado(file.LogicalFileId);
        if (numbered) extension = await DetectNumberedFormatAsync(input, token);
        // Existing providers route by physical extension too. Numbered companions
        // need a hash-verified working copy on the same shared storage, not a
        // process-local temp path that another worker cannot read.
        if (DocumentProcessingService.SelectProcessor(extension) != DocumentProcessingProcessors.Unsupported) {
            var key = StorageProcessingDispatchIdentity.ForFile(claim.Intent, file);
            var work = paths.ResolveSafePath(root, ".docproc-input/" + key.Digest + "/input." + extension);
            var directory = Path.GetDirectoryName(work)!;
            RequireNoReparse(root, Path.Combine(root, "probe"), allowMissingFile: true);
            var cacheRoot = Path.Combine(root, ".docproc-input");
            Directory.CreateDirectory(cacheRoot);
            RequireNoReparse(root, Path.Combine(cacheRoot, "probe"), allowMissingFile: true);
            Directory.CreateDirectory(directory);
            RequireNoReparse(root, work, allowMissingFile: true);
            if (!File.Exists(work)) {
                var temporary = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try {
                    await using (var source = new FileStream(input, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        await source.CopyToAsync(target, token);
                    if (await StorageProcessingAdmissionService.Describe(file.Ordinal, file.LogicalFileId, temporary, token) != expected)
                        throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_CHANGED");
                    try { File.Move(temporary, work, false); }
                    catch (IOException) when (File.Exists(work)) { /* Another equivalent lease recovery prepared it. */ }
                }
                finally { if (File.Exists(temporary)) File.Delete(temporary); }
            }
            RequireNoReparse(root, work);
            if (await StorageProcessingAdmissionService.Describe(file.Ordinal, file.LogicalFileId, work, token) != expected)
                throw new StorageProcessingException("STORAGE_PROCESSING_INPUT_CACHE_CHANGED");
            input = work;
        }
        return new() {
            Success = true, SourceType = DocumentProcessingSources.StoredDocument,
            StableSourceId = "storage-file:" + StorageProcessingDispatchIdentity.ForFile(claim.Intent, file).Digest,
            InputFilePath = input, InputFileHash = file.FileHash, FileSizeBytes = file.SizeBytes, FileExtension = extension
        };
    }

    internal static void RequireNoReparse(string root, string path, bool allowMissingFile = false)
    {
        if (File.Exists(path)) {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new StorageProcessingException("STORAGE_PROCESSING_REPARSE_POINT");
        }
        else if (!allowMissingFile) throw new StorageProcessingException("STORAGE_PROCESSING_PHYSICAL_INCOMPLETE");
        var boundary = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (DirectoryInfo? part = new(Path.GetDirectoryName(path)!); part is not null; part = part.Parent) {
            if (!part.Exists || (part.Attributes & FileAttributes.ReparsePoint) != 0) throw new StorageProcessingException("STORAGE_PROCESSING_REPARSE_POINT");
            if (string.Equals(part.FullName.TrimEnd(Path.DirectorySeparatorChar), boundary, StringComparison.OrdinalIgnoreCase)) return;
        }
        throw new StorageProcessingException("STORAGE_PROCESSING_PATH_INVALID");
    }

    public static async Task<string> DetectNumberedFormatAsync(string path, CancellationToken token = default)
    {
        var bytes = new byte[8];
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var count = await stream.ReadAtLeastAsync(bytes, bytes.Length, false, token);
        if (count >= 4 && (bytes.AsSpan(0, 4).SequenceEqual(new byte[] { 0x49,0x49,0x2a,0 }) || bytes.AsSpan(0,4).SequenceEqual(new byte[] { 0x4d,0x4d,0,0x2a }))) return "tif";
        if (count >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff) return "jpg";
        if (count >= 8 && bytes.AsSpan().SequenceEqual(new byte[] { 0x89,0x50,0x4e,0x47,0x0d,0x0a,0x1a,0x0a })) return "png";
        if (count >= 5 && Encoding.ASCII.GetString(bytes,0,5) == "%PDF-") return "pdf";
        if (count >= 2 && bytes[0] == 'B' && bytes[1] == 'M') return "bmp";
        if (count >= 4 && bytes[0] == 'P' && bytes[1] == 'K' && bytes[2] == 3 && bytes[3] == 4) {
            stream.Position = 0;
            try {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Read, true);
                if (archive.GetEntry("word/document.xml") is not null) return "docx";
                if (archive.GetEntry("xl/workbook.xml") is not null) return "xlsx";
            }
            catch (InvalidDataException) { return "unsupported"; }
        }
        return "unsupported";
    }
}
