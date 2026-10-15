using System.Text.Json;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public sealed class ManagedDestinationPreviewTokenOptions
{
    public const string SectionName = "WorkflowTermination:ManagedDestinationPreviewToken";
    public int SchemaVersion { get; set; } = 1;
    public string Purpose { get; set; } = "DocuArchi.Workflow.ManagedDestinationPreview.v1";
    public TimeSpan TimeToLive { get; set; }
    public bool SharedKeyRingConfirmed { get; set; }
}

public enum ManagedDestinationPreviewTokenStatus
{
    Valid = 0,
    Invalid = 1
}

public sealed record ManagedDestinationPreviewTokenValidation(
    ManagedDestinationPreviewTokenStatus Status,
    ManagedDestinationPreviewTokenPayload? Payload)
{
    public bool IsValid => Status == ManagedDestinationPreviewTokenStatus.Valid && Payload is not null;
}

public interface IManagedDestinationPreviewTokenService
{
    string Issue(WorkflowManagedDestinationResolution resolution);
    ManagedDestinationPreviewTokenValidation Validate(string token);
}

public sealed class ManagedDestinationPreviewTokenService : IManagedDestinationPreviewTokenService
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ITimeLimitedDataProtector _protector;
    private readonly ManagedDestinationPreviewTokenOptions _options;
    private readonly TimeProvider _timeProvider;

    public ManagedDestinationPreviewTokenService(
        IDataProtectionProvider provider,
        IOptions<ManagedDestinationPreviewTokenOptions> options,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(provider);
        ArgumentNullException.ThrowIfNull(options);
        _options = options.Value;
        ValidateOptions(_options);
        _protector = provider.CreateProtector(_options.Purpose).ToTimeLimitedDataProtector();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public string Issue(WorkflowManagedDestinationResolution resolution)
    {
        ArgumentNullException.ThrowIfNull(resolution);
        if (!resolution.IsReady) throw new ArgumentException(
            "A ready managed destination resolution is required.", nameof(resolution));
        var issuedAt = _timeProvider.GetUtcNow();
        var payload = new ManagedDestinationPreviewTokenPayload(
            _options.SchemaVersion,
            resolution.PolicyVersion,
            resolution.RadicacionStateId,
            resolution.TaskId,
            resolution.TokenVersion,
            resolution.ManagementActorId,
            resolution.WorkflowActorId,
            resolution.RouteId,
            resolution.SourceActivityId,
            resolution.DestinationWorkflowUserId,
            resolution.DestinationWorkflowGroupId,
            resolution.DestinationActivityId,
            resolution.ResponseId,
            resolution.TemplateId,
            resolution.Fingerprint,
            issuedAt,
            issuedAt.Add(_options.TimeToLive));
        return _protector.Protect(JsonSerializer.Serialize(payload, JsonOptions), payload.ExpiresAtUtc);
    }

    public ManagedDestinationPreviewTokenValidation Validate(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return Invalid();
        try
        {
            var json = _protector.Unprotect(token, out var expiration);
            var payload = JsonSerializer.Deserialize<ManagedDestinationPreviewTokenPayload>(json, JsonOptions);
            var now = _timeProvider.GetUtcNow();
            if (payload is null
                || payload.SchemaVersion != _options.SchemaVersion
                || payload.ExpiresAtUtc != expiration
                || payload.IssuedAtUtc > now
                || payload.ExpiresAtUtc <= now
                || payload.ExpiresAtUtc - payload.IssuedAtUtc != _options.TimeToLive
                || !IsStructurallyValid(payload))
                return Invalid();
            return new(ManagedDestinationPreviewTokenStatus.Valid, payload);
        }
        catch (Exception exception) when (exception is CryptographicException
            or JsonException
            or FormatException)
        {
            return Invalid();
        }
    }

    private static bool IsStructurallyValid(ManagedDestinationPreviewTokenPayload value) =>
        value.RadicacionStateId > 0
        && value.TaskId > 0
        && value.TokenVersion > 0
        && value.ManagementActorId > 0
        && value.WorkflowActorId > 0
        && value.RouteId > 0
        && value.SourceActivityId > 0
        && value.DestinationWorkflowUserId > 0
        && value.DestinationWorkflowGroupId > 0
        && value.DestinationActivityId > 0
        && value.ResponseId > 0
        && value.TemplateId > 0
        && !string.IsNullOrWhiteSpace(value.PolicyVersion)
        && value.Fingerprint.Length == 64;

    private static void ValidateOptions(ManagedDestinationPreviewTokenOptions value)
    {
        if (value.SchemaVersion <= 0) throw new OptionsValidationException(
            ManagedDestinationPreviewTokenOptions.SectionName,
            typeof(ManagedDestinationPreviewTokenOptions),
            ["SchemaVersion must be positive."]);
        if (string.IsNullOrWhiteSpace(value.Purpose)) throw new OptionsValidationException(
            ManagedDestinationPreviewTokenOptions.SectionName,
            typeof(ManagedDestinationPreviewTokenOptions),
            ["Purpose is required."]);
        if (value.TimeToLive < TimeSpan.FromSeconds(30)
            || value.TimeToLive > TimeSpan.FromMinutes(15))
            throw new OptionsValidationException(
                ManagedDestinationPreviewTokenOptions.SectionName,
                typeof(ManagedDestinationPreviewTokenOptions),
                ["TimeToLive must be between 30 seconds and 15 minutes."]);
        if (!value.SharedKeyRingConfirmed) throw new OptionsValidationException(
            ManagedDestinationPreviewTokenOptions.SectionName,
            typeof(ManagedDestinationPreviewTokenOptions),
            ["A persistent shared Data Protection key ring must be explicitly confirmed."]);
    }

    private static ManagedDestinationPreviewTokenValidation Invalid() =>
        new(ManagedDestinationPreviewTokenStatus.Invalid, null);
}
