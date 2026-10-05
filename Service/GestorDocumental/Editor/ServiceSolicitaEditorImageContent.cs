using System.Security.Cryptography;
using System.Text;
using MiApp.Models.Models.GestorDocumental.Editor;
using MiApp.Repository.Repositorio.GestorDocumental.Editor;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Editor;

public enum EditorImageContentStatus
{
    Success,
    ValidationError,
    NotFound,
    UnsupportedStorage,
    IntegrityError,
    InfrastructureError
}

public sealed record EditorImageContentResult
{
    public required EditorImageContentStatus Status { get; init; }
    public string? ErrorCode { get; init; }
    public string? ImageUid { get; init; }
    public string? ContentType { get; init; }
    public string? StorageTypeCode { get; init; }
    public long PersistedFileSize { get; init; }
    public byte[]? Bytes { get; init; }
    public long ContentLength => Bytes?.LongLength ?? 0;
}

public interface IServiceSolicitaEditorImageContent
{
    Task<EditorImageContentResult> GetAsync(
        string? imageUid,
        string? defaultDbAlias,
        CancellationToken cancellationToken = default);
}

/// <summary>Validates and retrieves protected editor image content.</summary>
public sealed class ServiceSolicitaEditorImageContent : IServiceSolicitaEditorImageContent
{
    private static readonly IReadOnlyDictionary<string, string> AllowedContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/png"] = "image/png",
            ["image/jpeg"] = "image/jpeg",
            ["image/jpg"] = "image/jpeg",
            ["image/webp"] = "image/webp"
        };

    private readonly ISolicitaEditorImageContentRepository _repository;
    private readonly ILogger<ServiceSolicitaEditorImageContent> _logger;

    public ServiceSolicitaEditorImageContent(
        ISolicitaEditorImageContentRepository repository,
        ILogger<ServiceSolicitaEditorImageContent> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>
    /// Retrieves an active DB-backed image using a normalized GUID and a trusted company alias.
    /// </summary>
    public async Task<EditorImageContentResult> GetAsync(
        string? imageUid,
        string? defaultDbAlias,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!TryNormalizeUid(imageUid, out var normalizedUid))
        {
            return Error(EditorImageContentStatus.ValidationError, EditorImageContentErrorCatalog.UidInvalid);
        }

        if (string.IsNullOrWhiteSpace(defaultDbAlias))
        {
            return Error(EditorImageContentStatus.ValidationError, EditorImageContentErrorCatalog.ClaimInvalid);
        }

        var uidHash = HashUid(normalizedUid);
        var repositoryResult = await _repository
            .GetActiveByUidAsync(normalizedUid, defaultDbAlias.Trim(), cancellationToken)
            .ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();

        switch (repositoryResult.Status)
        {
            case EditorImageContentRepositoryStatus.NotFound:
                return Error(EditorImageContentStatus.NotFound, EditorImageContentErrorCatalog.NotFound);
            case EditorImageContentRepositoryStatus.Duplicate:
                _logger.LogError(
                    "Editor image integrity failure. Stage={Stage} ImageUidHash={ImageUidHash} ErrorCode={ErrorCode}",
                    "repository",
                    uidHash,
                    EditorImageContentErrorCatalog.ContentInvalid);
                return Error(EditorImageContentStatus.IntegrityError, EditorImageContentErrorCatalog.ContentInvalid);
            case EditorImageContentRepositoryStatus.InfrastructureError:
                _logger.LogError(
                    "Editor image read failure. Stage={Stage} ImageUidHash={ImageUidHash} ErrorCode={ErrorCode} Detail={Detail}",
                    "repository",
                    uidHash,
                    EditorImageContentErrorCatalog.ReadFailed,
                    EditorImageContentErrorResponseFactory.Sanitize(repositoryResult.TechnicalDetail));
                return Error(EditorImageContentStatus.InfrastructureError, EditorImageContentErrorCatalog.ReadFailed);
        }

        var image = repositoryResult.Image;
        if (image is null)
        {
            return Error(EditorImageContentStatus.InfrastructureError, EditorImageContentErrorCatalog.ReadFailed);
        }

        if (image.DeletedAt is not null)
        {
            return Error(EditorImageContentStatus.NotFound, EditorImageContentErrorCatalog.NotFound);
        }

        if (!string.Equals(image.StorageTypeCode?.Trim(), "db", StringComparison.OrdinalIgnoreCase))
        {
            return Error(EditorImageContentStatus.UnsupportedStorage, EditorImageContentErrorCatalog.StorageUnsupported);
        }

        if (image.ImageBytes is not { Length: > 0 })
        {
            return Error(EditorImageContentStatus.IntegrityError, EditorImageContentErrorCatalog.ContentInvalid);
        }

        var persistedContentType = image.ContentType?.Trim();
        if (persistedContentType is null || !AllowedContentTypes.TryGetValue(persistedContentType, out var safeContentType))
        {
            return Error(EditorImageContentStatus.IntegrityError, EditorImageContentErrorCatalog.ContentInvalid);
        }

        if (image.FileSize != image.ImageBytes.LongLength)
        {
            _logger.LogWarning(
                "Editor image size mismatch. Stage={Stage} ImageUidHash={ImageUidHash} StorageTypeCode={StorageTypeCode} ContentType={ContentType} PersistedSize={PersistedSize} ActualSize={ActualSize}",
                "integrity",
                uidHash,
                "db",
                safeContentType,
                image.FileSize,
                image.ImageBytes.LongLength);
        }

        return new EditorImageContentResult
        {
            Status = EditorImageContentStatus.Success,
            ImageUid = normalizedUid,
            ContentType = safeContentType,
            StorageTypeCode = "db",
            PersistedFileSize = image.FileSize,
            Bytes = image.ImageBytes
        };
    }

    public static bool TryNormalizeUid(string? imageUid, out string normalizedUid)
    {
        normalizedUid = string.Empty;
        if (string.IsNullOrWhiteSpace(imageUid) || !Guid.TryParse(imageUid.Trim(), out var parsed))
        {
            return false;
        }

        normalizedUid = parsed.ToString("N").ToLowerInvariant();
        return true;
    }

    public static string HashUid(string? imageUid)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(imageUid ?? string.Empty));
        return Convert.ToHexString(bytes)[..12].ToLowerInvariant();
    }

    private static EditorImageContentResult Error(EditorImageContentStatus status, string code) =>
        new()
        {
            Status = status,
            ErrorCode = code
        };
}
