using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.AgentContext.ContextoHistorico;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.Comun;
using MiApp.Models.Models.GestionCorrespondencia.AgentContext.ContextoHistorico;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.AgentContext.Comun;

public sealed class AgentContextHistoricalOptions
{
    public bool Enabled { get; set; }
    public int EvidenceRetentionDays { get; set; }
}
public interface IAgentContextHistoricalAdapter
{
    bool Enabled { get; }
    Task<List<RespuestaHistoricalDocumentReadModel>> AuthorizeAsync(IEnumerable<RespuestaHistoricalDocumentReadModel> rows, string alias);
    Task<AgentContextEnvelope> AdaptAsync(RespuestaHistoricalContextResponseDto dto, IReadOnlyCollection<RespuestaHistoricalDocumentReadModel> documents, string alias, int actorId);
}
public interface IAgentContextSourceResolver
{
    Task<AgentContextResolvedSource> ResolveAsync(string contextRequestId, string sourceType, string stableSourceId, string fragmentId);
}
public sealed class AgentContextHistoricalAdapter(IAgentContextEvidenceRepository evidence, IDbConnectionFactory connections,
    ICurrentUserService current, IOptions<AgentContextHistoricalOptions> options, IOptions<StorageProcessingOptions> storage)
    : IAgentContextHistoricalAdapter, IAgentContextSourceResolver
{
    public bool Enabled => options.Value.Enabled;
    private string Scope(string alias)
    {
        if (!connections.GetAvailableAliases().Contains(alias, StringComparer.OrdinalIgnoreCase)) throw new UnauthorizedAccessException();
        var configured = storage.Value.BaseScopes.Where(p => string.Equals(p.Key, alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (configured.Length != 1) throw new InvalidOperationException("CONTEXT_SCOPE_UNCONFIGURED");
        return StorageProcessingCanonicalIdentity.Required(configured[0].Value, 120);
    }
    private long DaUser()
    {
        if (!long.TryParse(current.GetClaimValue("IdUsuarioDa"), out var id) || id <= 0) throw new UnauthorizedAccessException();
        return id;
    }
    public async Task<List<RespuestaHistoricalDocumentReadModel>> AuthorizeAsync(IEnumerable<RespuestaHistoricalDocumentReadModel> rows, string alias)
    {
        Scope(alias); var user = DaUser();
        var allowed = new List<RespuestaHistoricalDocumentReadModel>();
        foreach (var row in rows)
            if (row.IdDocumento is > 0 && row.Gabinete is not null && await evidence.CanReadAsync(user, row.Gabinete, row.IdDocumento.Value, alias)) allowed.Add(row);
        return allowed;
    }
    private static string Stable(string scope, RespuestaHistoricalDocumentReadModel row) =>
        StorageProcessingCanonicalIdentity.Document(new(new("server", scope), row.Gabinete!, row.IdDocumento!.Value)).Digest;
    public async Task<AgentContextEnvelope> AdaptAsync(RespuestaHistoricalContextResponseDto dto,
        IReadOnlyCollection<RespuestaHistoricalDocumentReadModel> documents, string alias, int actorId)
    {
        var scope = Scope(alias);
        var days = options.Value.EvidenceRetentionDays;
        if (days is < 1 or > 36500) throw new InvalidOperationException("CONTEXT_RETENTION_UNCONFIGURED");
        var truncated = dto.Limits.Truncated || dto.SourceCoverage.Truncated;
        var envelope = new AgentContextEnvelope { RequestId = dto.RequestId, ContextRequestId = Guid.NewGuid().ToString("D"),
            ContextStatus = dto.ContextStatus is "ready" or "partial" or "empty" or "stale" ? dto.ContextStatus : "partial",
            Limits = new() { Truncated = truncated }, Warnings = [..dto.Warnings], MissingData = [..dto.DatosFaltantes] };
        var refs = new List<AgentContextEvidenceSource>();
        if (!dto.SourceCoverage.FragmentosOmitidos)
        foreach (var document in documents)
        {
            var provenance = Provenance(document);
            if (provenance is null || document.IdDocumento is not > 0 || document.Gabinete is null)
            { envelope.Warnings.Add("source_not_found"); continue; }
            foreach (var fragment in Fragments(document.FragmentsJson))
            {
                if (refs.Count >= 500) { truncated = true; envelope.Limits.Truncated = true; envelope.Warnings.Add("source_limit"); break; }
                if (!SafeId(fragment.Id, 350)) { envelope.Warnings.Add("source_not_found"); continue; }
                var stable = Stable(scope, document);
                envelope.Sources.Add(new() { SourceType = "historico", StableSourceId = stable,
                    SourceVersion = provenance.Value.Version, ExtractionRef = provenance.Value.Extraction,
                    FragmentId = fragment.Id, ContextRequestId = envelope.ContextRequestId });
                refs.Add(new() { DocumentContextId = document.Id, StableSourceId = stable, SourceVersion = provenance.Value.Version,
                    ExtractionRef = provenance.Value.Extraction, FragmentId = fragment.Id, TextDigest = AgentContextDigest.Of(fragment.Text) });
            }
        }
        if (truncated || dto.SourceCoverage.FragmentosOmitidos || dto.SourceCoverage.ResumenOmitido
            || envelope.Warnings.Contains("source_not_found") || (documents.Count > 0 && refs.Count == 0))
            envelope.ContextStatus = envelope.ContextStatus == "stale" ? "stale" : "partial";
        envelope.Warnings = envelope.Warnings.Distinct().ToList();
        var json = JsonSerializer.Serialize(refs); var now = DateTime.UtcNow;
        await evidence.SaveAsync(new() { scope_key = scope, context_call_id = envelope.ContextRequestId,
            request_id = dto.RequestId, actor_id = actorId, reference_set_json = json, payload_digest = AgentContextDigest.Of(json),
            truncated = truncated, created_at = now, expires_at = now.AddDays(days) }, alias);
        return envelope;
    }
    public async Task<AgentContextResolvedSource> ResolveAsync(string contextRequestId, string sourceType, string stableSourceId, string fragmentId)
    {
        if (!Enabled || !Guid.TryParseExact(contextRequestId, "D", out _) || sourceType != "historico" || !SafeId(fragmentId, 350)) return new("source_not_found");
        var alias = current.GetClaimValue("defaulalias");
        if (string.IsNullOrWhiteSpace(alias)) return new("access_denied");
        string scope; long user;
        try { scope = Scope(alias); user = DaUser(); } catch (UnauthorizedAccessException) { return new("access_denied"); }
        catch (InvalidOperationException) { return new("source_not_found"); }
        var record = await evidence.GetAsync(scope, contextRequestId, alias);
        if (record is null || record.expires_at <= DateTime.UtcNow || AgentContextDigest.Of(record.reference_set_json) != record.payload_digest) return new("source_not_found");
        List<AgentContextEvidenceSource>? refs;
        try { refs = JsonSerializer.Deserialize<List<AgentContextEvidenceSource>>(record.reference_set_json); } catch (JsonException) { return new("source_not_found"); }
        var matches = refs?.Where(s => s.SourceType == sourceType && s.StableSourceId == stableSourceId && s.FragmentId == fragmentId).Take(2).ToArray();
        var source = matches?.Length == 1 ? matches[0] : null;
        if (source is null) return new("source_not_found", Truncated: record.truncated);
        var document = await evidence.DocumentAsync(source.DocumentContextId, alias);
        if (document?.IdDocumento is not > 0 || document.Gabinete is null) return new("source_not_found", Truncated: record.truncated);
        if (!await evidence.CanReadAsync(user, document.Gabinete, document.IdDocumento.Value, alias)) return new("access_denied");
        var provenance = Provenance(document);
        if (provenance is null || provenance.Value.Version != source.SourceVersion || provenance.Value.Extraction != source.ExtractionRef
            || Stable(scope, document) != source.StableSourceId) return new("source_not_found", Truncated: record.truncated);
        var fragment = Fragments(document.FragmentsJson).SingleOrDefault(f => f.Id == fragmentId);
        if (fragment.Text is null || AgentContextDigest.Of(fragment.Text) != source.TextDigest) return new("source_not_found", Truncated: record.truncated);
        return new(record.truncated ? "truncated_context" : "resolved", fragment.Text, record.truncated);
    }
    private static bool SafeId(string? value, int max) => value is not null && value.Length <= max && Regex.IsMatch(value, "\\A[A-Za-z0-9_:-]+\\z");
    private static (string Version, string Extraction)? Provenance(RespuestaHistoricalDocumentReadModel document)
    {
        try
        {
            using var json = JsonDocument.Parse(document.MetadataJson ?? "{}");
            // These fields must be persisted by the producer. No fallback to version=1, timestamps or local sequence.
            if (!json.RootElement.TryGetProperty("sourceVersion", out var version) || !json.RootElement.TryGetProperty("extractionRef", out var extraction)) return null;
            var v = version.GetString(); var e = extraction.GetString();
            return SafeId(v, 120) && SafeId(e, 120) ? (v!, e!) : null;
        } catch (JsonException) { return null; } catch (InvalidOperationException) { return null; }
    }
    private static IEnumerable<(string Id, string Text)> Fragments(string? value)
    {
        var result = new List<(string, string)>();
        try
        {
            using var json = JsonDocument.Parse(value ?? "[]");
            if (json.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in json.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var fields = item.EnumerateObject().ToArray();
                if (fields.GroupBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1)) continue;
                var properties = fields.ToDictionary(p => p.Name, p => p.Value, StringComparer.OrdinalIgnoreCase);
                if (properties.TryGetValue("FragmentId", out var id) && properties.TryGetValue("Text", out var text)
                    && id.ValueKind == JsonValueKind.String && text.ValueKind == JsonValueKind.String)
                    result.Add((id.GetString()!, text.GetString()!));
            }
        } catch (JsonException) { }
        return result.GroupBy(f => f.Item1, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
    }
}
