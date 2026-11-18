using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.Email;

namespace MiApp.Services.Service.Email.Attachments;

/// <summary>Shared persistent volume reserved for email. Never writes to the document cabinet.</summary>
public sealed class FileEmailAttachmentStore(IOptions<EmailAttachmentOptions> settings,
    IEmailAttachmentSource source, IEmailAttachmentScanner scanner) : IEmailAttachmentStore
{
    private readonly EmailAttachmentOptions options = settings.Value;

    public async Task<string> PrepareAsync(EmailAttachmentSourceRequest request, EmailAttachmentContext context, CancellationToken ct)
    {
        EnsureEnabled();
        ValidateContext(context);
        if (!EmailAttachmentManifest.SafeName(request.FileName)
            || !options.AllowedContentTypes.Contains(request.ContentType, StringComparer.Ordinal))
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_INVALID", true);
        // The authorizer opens the source; no user-supplied physical path is accepted by this store.
        await using var input = await source.OpenAuthorizedAsync(request, context, ct);
        var reference = Guid.NewGuid().ToString("N");
        var dataPath = Resolve(reference, ".bin");
        var metadataPath = Resolve(reference, ".json");
        try
        {
            long size = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var output = new FileStream(dataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await input.ReadAsync(buffer, ct)) > 0)
                {
                    size = checked(size + read);
                    if (size > options.MaxFileBytes) throw new EmailAttachmentException("EMAIL_ATTACHMENT_LIMIT_EXCEEDED", true);
                    hash.AppendData(buffer, 0, read);
                    await output.WriteAsync(buffer.AsMemory(0, read), ct);
                }
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }
            await using (var scanInput = new FileStream(dataPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                if (!await scanner.IsSafeAsync(scanInput, request.ContentType, ct))
                    throw new EmailAttachmentException("EMAIL_ATTACHMENT_CONTENT_REJECTED", true);
            var metadata = new RaEmailOutboxAdjunto
            {
                ReferenciaArchivo = reference, NombreArchivo = request.FileName, TipoContenido = request.ContentType,
                TamanoBytes = size, HashSha256 = Convert.ToHexStringLower(hash.GetHashAndReset()), Orden = 1,
                RolAdjunto = request.Role, NombreGabineteOrigen = request.Cabinet, IdDocumentoOrigen = request.DocumentId,
                VersionOrigen = request.Version, CreatedAt = DateTime.UtcNow,
                CreatedBy = context.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            };
            EmailAttachmentManifest.Validate([metadata], options);
            await using var json = new FileStream(metadataPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous | FileOptions.WriteThrough);
            await JsonSerializer.SerializeAsync(json, new PreparedEmailAttachment(reference, context, metadata), cancellationToken: ct);
            await json.FlushAsync(ct);
            json.Flush(flushToDisk: true);
            return reference;
        }
        catch
        {
            // Only new, uncommitted files owned by this preparation. Never delete a persisted email attachment.
            try { File.Delete(metadataPath); File.Delete(dataPath); }
            catch (Exception cleanupError) when (cleanupError is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    public async Task<PreparedEmailAttachment> DescribeAsync(string reference, EmailAttachmentContext context, CancellationToken ct)
    {
        EnsureEnabled();
        ValidateContext(context);
        try
        {
            await using var json = new FileStream(Resolve(reference, ".json"), FileMode.Open, FileAccess.Read, FileShare.Read);
            if (json.Length > 16384) throw new EmailAttachmentException("EMAIL_ATTACHMENT_INVALID", true);
            var prepared = await JsonSerializer.DeserializeAsync<PreparedEmailAttachment>(json, cancellationToken: ct);
            if (prepared is null || prepared.Reference != reference || prepared.Context != context
                || prepared.Metadata.ReferenciaArchivo != reference)
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_ACCESS_DENIED", true);
            EmailAttachmentManifest.Validate([prepared.Metadata], options);
            await ReadVerifiedAsync(prepared.Metadata, ct);
            return prepared;
        }
        catch (FileNotFoundException) { throw new EmailAttachmentException("EMAIL_ATTACHMENT_MISSING", true); }
        catch (JsonException) { throw new EmailAttachmentException("EMAIL_ATTACHMENT_INVALID", true); }
    }

    public async Task<EmailAttachmentContent> ReadVerifiedAsync(RaEmailOutboxAdjunto metadata, CancellationToken ct)
    {
        EnsureEnabled();
        EmailAttachmentManifest.Validate([metadata], options);
        try
        {
            await using var input = new FileStream(Resolve(metadata.ReferenciaArchivo, ".bin"), FileMode.Open,
                FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (input.Length != metadata.TamanoBytes || input.Length > options.MaxFileBytes)
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_INTEGRITY_INVALID", true);
            var bytes = new byte[checked((int)input.Length)];
            await input.ReadExactlyAsync(bytes, ct);
            var actual = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(actual, metadata.HashSha256, StringComparison.Ordinal))
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_INTEGRITY_INVALID", true);
            return new(metadata.NombreArchivo, metadata.TipoContenido, bytes);
        }
        catch (FileNotFoundException) { throw new EmailAttachmentException("EMAIL_ATTACHMENT_MISSING", true); }
    }

    private string Resolve(string reference, string extension)
    {
        if (reference is null || reference.Length != 32 || reference.Any(c => !"0123456789abcdef".Contains(c)))
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_REFERENCE_INVALID", true);
        var root = Path.GetFullPath(options.StorageRoot);
        if (!Directory.Exists(root)) throw new EmailAttachmentException("EMAIL_ATTACHMENT_STORAGE_UNAVAILABLE", false);
        for (DirectoryInfo? dir = new(root); dir is not null; dir = dir.Parent)
            if ((dir.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new EmailAttachmentException("EMAIL_ATTACHMENT_STORAGE_INVALID", true);
        var path = Path.Combine(root, reference + extension);
        if (File.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_REFERENCE_INVALID", true);
        return path;
    }

    private void EnsureEnabled()
    {
        if (!options.Enabled || !options.IsValid()) throw new EmailAttachmentException("EMAIL_ATTACHMENTS_DISABLED", true);
    }

    private static void ValidateContext(EmailAttachmentContext context)
    {
        if (context.CompanyId <= 0 || context.UserId <= 0 || string.IsNullOrWhiteSpace(context.DatabaseAlias)
            || string.IsNullOrWhiteSpace(context.ProcessCode) || string.IsNullOrWhiteSpace(context.BusinessEntity)
            || string.IsNullOrWhiteSpace(context.BusinessId))
            throw new EmailAttachmentException("EMAIL_ATTACHMENT_ACCESS_DENIED", true);
    }
}
