using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;
using MiApp.DTOs.DTOs.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.DataAccess;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;

/// <summary>Administra políticas y operaciones durables sin ejecutar extracción dentro de HTTP.</summary>
public interface IStorageProcessingAdministrationService
{
    /// <summary>Consulta configuración y política efectiva en el ámbito administrativo acreditado.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Política segura con las revisiones base y de gabinete.</returns>
    Task<StorageProcessingPolicyDto> ConsultarPoliticaAsync(StorageProcessingPolicyQueryDto request, CancellationToken token = default);
    /// <summary>Valida perfil y límites antes de guardar política y auditoría mediante revisión optimista.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Política persistida y efectiva; un conflicto no produce auditoría de éxito.</returns>
    Task<StorageProcessingPolicyDto> ActualizarPoliticaAsync(UpdateStorageProcessingPolicyRequestDto request, string requestId, CancellationToken token = default);
    /// <summary>Actualiza solo la pausa operativa sin exigir un motor válido para detener el procesamiento.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Pausa configurada, pausa efectiva y revisión confirmada.</returns>
    Task<StorageProcessingPauseDto> ActualizarPausaAsync(UpdateStorageProcessingPauseRequestDto request, string requestId, CancellationToken token = default);
    /// <summary>Consulta intenciones por gabinete con filtros y paginación acotada.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Página sin scopes, snapshots ni ubicaciones privadas.</returns>
    Task<StorageProcessingIntentPageDto> ConsultarIntencionesAsync(StorageProcessingIntentQueryDto request, CancellationToken token = default);
    /// <summary>Consulta una intención visible en el ámbito administrativo.</summary>
    /// <param name="intentId">Identificador positivo de intención.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Detalle público seguro o rechazo si no es visible.</returns>
    Task<StorageProcessingIntentSummaryDto> ConsultarIntencionAsync(long intentId, CancellationToken token = default);
    /// <summary>Recupera replay equivalente o verifica la versión antes de aceptar un reintento durable.</summary>
    /// <param name="intentId">Identificador positivo de intención.</param>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Identidad original en replay o nueva aceptación sin ejecución de OCR.</returns>
    Task<StorageProcessingOperationAcceptedDto> SolicitarReintentoIntencionAsync(long intentId, RetryStorageProcessingIntentRequestDto request, string requestId, CancellationToken token = default);
    /// <summary>Registra operación y backfill existentes de forma atómica bajo el actor del servidor.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Aceptación durable que conserva la pausa y no crea jobs en HTTP.</returns>
    Task<StorageProcessingOperationAcceptedDto> IniciarBackfillAsync(StartStorageProcessingBackfillRequestDto request, string requestId, CancellationToken token = default);
    /// <summary>Proyecta el estado actual del recurso durable sin exponer comandos internos de reanudación.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Estado y contadores con checkpoint opaco del recurso original.</returns>
    Task<StorageProcessingOperationStatusDto> ConsultarOperacionAsync(string operationId, CancellationToken token = default);
    /// <summary>Recupera replay o acepta la reanudación sin sustituir la identidad pública ni el checkpoint original.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Aceptación enlazada a la operación original.</returns>
    Task<StorageProcessingOperationAcceptedDto> ReanudarOperacionAsync(string operationId, ResumeStorageProcessingOperationRequestDto request, string requestId, CancellationToken token = default);
}

/// <summary>Coordina administración autenticada y comandos atómicos reutilizando el motor existente.</summary>
/// <param name="currentUser">Sesión firmada y permiso administrativo.</param>
/// <param name="connections">Catálogo de alias configurados.</param>
/// <param name="settings">Ámbitos y gate de integración del servidor.</param>
/// <param name="dispatchSettings">Gate de despacho del servidor.</param>
/// <param name="identities">Resolvedor existente de gabinete canónico.</param>
/// <param name="policies">Persistencia de política y auditoría optimista.</param>
/// <param name="policyResolver">Resolvedor existente de herencia y límites.</param>
/// <param name="reads">Lecturas de intención, perfil y motor del ámbito.</param>
/// <param name="operations">Registro transaccional de comandos y replay.</param>
/// <param name="backfills">Estado y checkpoint del backfill existente.</param>
/// <param name="versions">Verificación pura del conjunto físico, independiente de flags.</param>
public sealed class StorageProcessingAdministrationService(ICurrentUserService currentUser, IDbConnectionFactory connections,
    IOptions<StorageProcessingOptions> settings, IOptions<StorageProcessingDispatchOptions> dispatchSettings,
    IStorageProcessingIdentityResolver identities, IStorageProcessingPolicyRepository policies,
    IStorageProcessingPolicyResolver policyResolver, IStorageProcessingAdministrativeReadRepository reads,
    IStorageProcessingAdministrativeOperationRepository operations, IStorageProcessingBackfillRepository backfills,
    IStorageProcessingTextVersionService versions) : IStorageProcessingAdministrationService
{
    private const string Prefix = "/api/document-processing/storage/operations/";
    private bool DespachoHabilitado => settings.Value.Enabled && dispatchSettings.Value.Enabled;

    /// <summary>Consulta configuración y política efectiva en el ámbito administrativo acreditado.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Política segura con las revisiones base y de gabinete.</returns>
    public async Task<StorageProcessingPolicyDto> ConsultarPoliticaAsync(StorageProcessingPolicyQueryDto request, CancellationToken token = default)
    {
        AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Consultar); ValidarSolicitud(request, "STORAGE_PROCESSING_POLICY_INVALID");
        var scope = ResolverAmbito(); var cabinet = await ResolverGabineteAsync(scope, request.Gabinete, token);
        var basis = await policies.GetAsync(scope, "", token);
        var cabinetPolicy = cabinet.Length == 0 ? null : await policies.GetAsync(scope, cabinet, token);
        try { return ProyectarPolitica(cabinet, basis, cabinetPolicy, await ResolverPoliticaAsync(scope, basis, cabinetPolicy, token)); }
        catch (StorageProcessingException error) when (error.Code == "STORAGE_PROCESSING_PROFILE_INVALID")
        { throw new StorageProcessingException("STORAGE_PROCESSING_QUERY_CONFIGURATION_INVALID", error); }
    }

    /// <summary>Valida perfil y límites antes de guardar política y auditoría mediante revisión optimista.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Política persistida y efectiva; un conflicto no produce auditoría de éxito.</returns>
    public async Task<StorageProcessingPolicyDto> ActualizarPoliticaAsync(UpdateStorageProcessingPolicyRequestDto request, string requestId, CancellationToken token = default)
    {
        var actor = AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Configurar); ValidarSolicitud(request, "STORAGE_PROCESSING_POLICY_INVALID");
        var scope = ResolverAmbito(); var cabinet = await ResolverGabineteAsync(scope, request.Gabinete, token);
        var basis = await policies.GetAsync(scope, "", token);
        var cabinetPolicy = cabinet.Length == 0 ? null : await policies.GetAsync(scope, cabinet, token);
        var current = cabinet.Length == 0 ? basis : cabinetPolicy;
        if ((current?.Revision ?? 0) != request.ExpectedRevision) throw new StorageProcessingException("STORAGE_PROCESSING_REVISION_CONFLICT");
        var desired = new StorageProcessingPolicy { ScopeKey = scope.ScopeKey, Cabinet = cabinet, Mode = request.Mode!,
            ProfileKey = request.ProfileKey, MaxBytes = request.MaxBytes, MaxPages = request.MaxPages, Paused = current?.Paused ?? false,
            Revision = checked(request.ExpectedRevision!.Value + 1) };
        if (cabinet.Length == 0) basis = desired; else cabinetPolicy = desired;
        var effective = await ResolverPoliticaAsync(scope, basis, cabinetPolicy, token);
        if (effective.Enabled && effective.ProfileKey is not null)
        {
            var profile = await reads.ConsultarPerfilConfiguradoAsync(scope, effective.ProfileKey, token);
            if (profile is not null && (request.MaxBytes.HasValue && profile.MaxFileBytes.HasValue && request.MaxBytes > profile.MaxFileBytes
                || request.MaxPages.HasValue && profile.MaxPages.HasValue && request.MaxPages > profile.MaxPages))
                throw new StorageProcessingException("STORAGE_PROCESSING_POLICY_INVALID");
        }
        var saved = await policies.SaveAsync(scope, desired, request.ExpectedRevision.Value, actor, requestId, token);
        if (cabinet.Length == 0) basis = saved; else cabinetPolicy = saved;
        return ProyectarPolitica(cabinet, basis, cabinetPolicy, effective);
    }

    /// <summary>Actualiza solo la pausa operativa sin exigir un motor válido para detener el procesamiento.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Pausa configurada, pausa efectiva y revisión confirmada.</returns>
    public async Task<StorageProcessingPauseDto> ActualizarPausaAsync(UpdateStorageProcessingPauseRequestDto request, string requestId, CancellationToken token = default)
    {
        var actor = AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Operar); ValidarSolicitud(request, "STORAGE_PROCESSING_POLICY_INVALID");
        var scope = ResolverAmbito(); var cabinet = await ResolverGabineteAsync(scope, request.Gabinete, token);
        var basis = await policies.GetAsync(scope, "", token);
        var cabinetPolicy = cabinet.Length == 0 ? null : await policies.GetAsync(scope, cabinet, token);
        var current = cabinet.Length == 0 ? basis : cabinetPolicy;
        var desired = new StorageProcessingPolicy { ScopeKey = scope.ScopeKey, Cabinet = cabinet,
            Mode = current?.Mode ?? (cabinet.Length == 0 ? "disabled" : "inherit"), ProfileKey = current?.ProfileKey,
            MaxBytes = current?.MaxBytes, MaxPages = current?.MaxPages, Paused = request.Paused!.Value };
        var saved = await policies.SaveAsync(scope, desired, request.ExpectedRevision!.Value, actor, requestId, token);
        return new() { Gabinete = cabinet.Length == 0 ? null : cabinet, Paused = saved.Paused, Revision = saved.Revision,
            EffectivePaused = saved.Paused || cabinet.Length > 0 && basis?.Paused == true };
    }

    /// <summary>Consulta intenciones por gabinete con filtros y paginación acotada.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Página sin scopes, snapshots ni ubicaciones privadas.</returns>
    public async Task<StorageProcessingIntentPageDto> ConsultarIntencionesAsync(StorageProcessingIntentQueryDto request, CancellationToken token = default)
    {
        AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Consultar); ValidarSolicitud(request, "STORAGE_PROCESSING_QUERY_INVALID");
        var scope = ResolverAmbito(); var cabinet = await ResolverGabineteAsync(scope, request.Gabinete, token);
        var page = await reads.ConsultarIntencionesAsync(scope, cabinet, request.DocumentId, request.Status, request.Page, request.PageSize, token);
        return new() { Items = page.Items.Select(ProyectarIntencion).ToArray(), Page = page.Page, PageSize = page.PageSize, Total = page.Total };
    }

    /// <summary>Consulta una intención visible en el ámbito administrativo.</summary>
    /// <param name="intentId">Identificador positivo de intención.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Detalle público seguro o rechazo si no es visible.</returns>
    public async Task<StorageProcessingIntentSummaryDto> ConsultarIntencionAsync(long intentId, CancellationToken token = default)
    {
        AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Consultar); var scope = ResolverAmbito();
        var row = await reads.ConsultarIntencionAsync(scope, intentId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
        await ResolverGabineteAsync(scope, row.Cabinet, token);
        return ProyectarIntencion(row);
    }

    /// <summary>Recupera replay equivalente o verifica la versión antes de aceptar un reintento durable.</summary>
    /// <param name="intentId">Identificador positivo de intención.</param>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Identidad original en replay o nueva aceptación sin ejecución de OCR.</returns>
    public async Task<StorageProcessingOperationAcceptedDto> SolicitarReintentoIntencionAsync(long intentId, RetryStorageProcessingIntentRequestDto request, string requestId, CancellationToken token = default)
    {
        var actor = AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Operar); ValidarSolicitud(request, "STORAGE_PROCESSING_OPERATION_INVALID");
        var scope = ResolverAmbito();
        var row = await reads.ConsultarIntencionAsync(scope, intentId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
        var identity = await identities.ResolveAsync(scope.Alias, row.Cabinet, row.DocumentId, token);
        var replay = await operations.ConsultarComandoEquivalenteAsync(scope, identity.Cabinet, "retry", intentId,
            request.ExpectedRevision!.Value, request.IdempotencyKey!, "retry", token);
        if (replay is not null) return ProyectarAceptacion(replay.OperationId, replay.Status);
        if (!await versions.VerificarVersionAsync(identity, row, token)) throw new StorageProcessingException("STORAGE_PROCESSING_RETRY_NOT_RECOVERABLE");
        var command = await operations.RegistrarReintentoAsync(identity, intentId, request.ExpectedRevision!.Value, request.IdempotencyKey!, row.ContentVersion!, DespachoHabilitado, actor, requestId, token);
        return ProyectarAceptacion(command.OperationId, command.Status);
    }

    /// <summary>Registra operación y backfill existentes de forma atómica bajo el actor del servidor.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Aceptación durable que conserva la pausa y no crea jobs en HTTP.</returns>
    public async Task<StorageProcessingOperationAcceptedDto> IniciarBackfillAsync(StartStorageProcessingBackfillRequestDto request, string requestId, CancellationToken token = default)
    {
        var actor = AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Operar); ValidarSolicitud(request, "STORAGE_PROCESSING_BACKFILL_INVALID");
        var scope = ResolverAmbito(); var identity = await identities.ResolveAsync(scope.Alias, request.Gabinete!, 1, token);
        var command = await operations.RegistrarBackfillAsync(identity, request.IdempotencyKey!, request.BatchSize, DespachoHabilitado, actor, requestId, token);
        return ProyectarAceptacion(command.OperationId, command.Status);
    }

    /// <summary>Proyecta el estado actual del recurso durable sin exponer comandos internos de reanudación.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Estado y contadores con checkpoint opaco del recurso original.</returns>
    public async Task<StorageProcessingOperationStatusDto> ConsultarOperacionAsync(string operationId, CancellationToken token = default)
    {
        AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Consultar); var scope = ResolverAmbito();
        var original = await operations.ConsultarComandoAsync(scope, operationId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_OPERATION_NOT_FOUND");
        if (original.Kind is not ("backfill" or "retry")) throw new StorageProcessingException("STORAGE_PROCESSING_OPERATION_NOT_FOUND");
        await ResolverGabineteAsync(scope, original.Cabinet, token);
        if (original.Kind == "backfill")
        {
            var row = await backfills.GetAsync(scope, original.Cabinet, original.BackfillId ?? 0, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_BACKFILL_NOT_FOUND");
            return new() { OperationId = original.OperationId, Kind = original.Kind, Gabinete = original.Cabinet, Status = row.Status,
                Revision = row.Revision, ProcessedCount = row.ProcessedCount, SkippedCount = row.SkippedCount, FailedCount = row.FailedCount,
                Checkpoint = StorageProcessingCanonicalIdentity.Encode("storage-public-checkpoint-v1", scope.ScopeKey, original.Cabinet,
                    StorageProcessingCanonicalIdentity.Number(row.Id), StorageProcessingCanonicalIdentity.Number(row.Revision), StorageProcessingCanonicalIdentity.Number(row.LastDocumentId)).Digest,
                CreatedAt = NormalizarFechaUtc(original.CreatedAt), UpdatedAt = NormalizarFechaUtcOpcional(row.UpdatedAt), FinishedAt = NormalizarFechaUtcOpcional(row.FinishedAt) };
        }
        var intent = await reads.ConsultarIntencionAsync(scope, original.TargetId ?? 0, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
        if (intent.Cabinet != original.Cabinet) throw new StorageProcessingException("STORAGE_PROCESSING_OPERATION_NOT_FOUND");
        var status = intent.Status switch { "completed" => "completed", "failed" => "failed", "paused" => "paused", "dispatched" => "running", "cancelled" or "obsolete" => "cancelled", _ => "accepted" };
        return new() { OperationId = original.OperationId, Kind = original.Kind, Gabinete = original.Cabinet, Status = status,
            Revision = intent.Revision, ProcessedCount = status == "completed" ? 1 : 0, FailedCount = status == "failed" ? 1 : 0,
            CreatedAt = NormalizarFechaUtc(original.CreatedAt), UpdatedAt = NormalizarFechaUtcOpcional(intent.UpdatedAt),
            FinishedAt = status is "completed" or "failed" or "cancelled" ? NormalizarFechaUtcOpcional(intent.UpdatedAt) : null };
    }

    /// <summary>Recupera replay o acepta la reanudación sin sustituir la identidad pública ni el checkpoint original.</summary>
    /// <param name="operationId">Identificador público opaco de la operación original.</param>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="requestId">Correlación de la petición original.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Aceptación enlazada a la operación original.</returns>
    public async Task<StorageProcessingOperationAcceptedDto> ReanudarOperacionAsync(string operationId, ResumeStorageProcessingOperationRequestDto request, string requestId, CancellationToken token = default)
    {
        var actor = AcreditarAdministrador(PermisosAdministrativosProcesamientoAlmacenamiento.Operar); ValidarSolicitud(request, "STORAGE_PROCESSING_OPERATION_INVALID");
        var scope = ResolverAmbito();
        var original = await operations.ConsultarComandoAsync(scope, operationId, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_OPERATION_NOT_FOUND");
        if (original.Kind is not ("backfill" or "retry")) throw new StorageProcessingException("STORAGE_PROCESSING_OPERATION_NOT_FOUND");
        await ResolverGabineteAsync(scope, original.Cabinet, token);
        var replay = await operations.ConsultarComandoEquivalenteAsync(scope, original.Cabinet, "resume", original.Id,
            request.ExpectedRevision!.Value, request.IdempotencyKey!, "resume", token);
        if (replay is not null) return ProyectarAceptacion(original.OperationId, replay.Status);
        string? verified = null;
        if (original.Kind == "retry")
        {
            var row = await reads.ConsultarIntencionAsync(scope, original.TargetId ?? 0, token) ?? throw new StorageProcessingException("STORAGE_PROCESSING_INTENT_NOT_FOUND");
            var identity = await identities.ResolveAsync(scope.Alias, row.Cabinet, row.DocumentId, token);
            if (!await versions.VerificarVersionAsync(identity, row, token)) throw new StorageProcessingException("STORAGE_PROCESSING_RETRY_NOT_RECOVERABLE");
            verified = row.ContentVersion;
        }
        var command = await operations.RegistrarReanudacionAsync(scope, original, request.ExpectedRevision!.Value, request.IdempotencyKey!, verified, DespachoHabilitado, actor, requestId, token);
        return ProyectarAceptacion(original.OperationId, command.Status);
    }

    /// <summary>Acredita la capacidad administrativa requerida y obtiene el actor de la sesión para auditoría.</summary>
    /// <param name="permisoRequerido">Capacidad del catálogo de procesamiento correspondiente al caso de uso.</param>
    /// <returns>Identificador administrativo acreditado por la sesión.</returns>
    /// <exception cref="StorageProcessingException">La sesión carece de la capacidad requerida.</exception>
    private int AcreditarAdministrador(string permisoRequerido)
    {
        if (!currentUser.HasPermission(permisoRequerido)) throw new StorageProcessingException("STORAGE_PROCESSING_ADMIN_REQUIRED");
        return currentUser.ResolveUsuarioIdOrThrow();
    }

    /// <summary>Resuelve alias autenticado y ámbito exclusivamente desde configuración de servidor.</summary>
    /// <returns>Base y ámbito únicos acreditados.</returns>
    private StorageProcessingScope ResolverAmbito()
    {
        var alias = currentUser.ResolveAliasOrThrow().ToLowerInvariant();
        if (!connections.GetAvailableAliases().Contains(alias, StringComparer.OrdinalIgnoreCase)) throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_MISSING");
        var entries = settings.Value.BaseScopes.Where(entry => string.Equals(entry.Key, alias, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1 || string.IsNullOrWhiteSpace(entries[0].Value)) throw new StorageProcessingException("STORAGE_PROCESSING_SCOPE_MISSING");
        return new(alias, StorageProcessingCanonicalIdentity.Required(entries[0].Value, 120));
    }

    /// <summary>Acredita un gabinete canónico en el ámbito o selecciona el nivel base.</summary>
    /// <param name="scope">Alias y ámbito acreditados por el servidor.</param>
    /// <param name="cabinet">Gabinete solicitado o nivel base cuando está ausente.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Gabinete resuelto o cadena vacía para política base.</returns>
    private async Task<string> ResolverGabineteAsync(StorageProcessingScope scope, string? cabinet, CancellationToken token)
    {
        if (string.IsNullOrEmpty(cabinet)) return "";
        var identity = await identities.ResolveAsync(scope.Alias, cabinet, 1, token);
        if (identity.Scope.ScopeKey != scope.ScopeKey) throw new StorageProcessingException("STORAGE_PROCESSING_IDENTITY_CONFLICT");
        return identity.Cabinet;
    }

    /// <summary>Reutiliza el resolvedor existente con perfil y motor configurados en la misma base.</summary>
    /// <param name="scope">Alias y ámbito acreditados por el servidor.</param>
    /// <param name="basis">Política base del mismo ámbito.</param>
    /// <param name="cabinet">Override persistido del gabinete o null.</param>
    /// <param name="token">Cancelación de la operación.</param>
    /// <returns>Política efectiva validada, sin modificar configuración.</returns>
    private async Task<StorageProcessingEffectivePolicy> ResolverPoliticaAsync(StorageProcessingScope scope, StorageProcessingPolicy? basis, StorageProcessingPolicy? cabinet, CancellationToken token)
    {
        var enabled = cabinet?.Mode == "enabled" || (cabinet?.Mode ?? "inherit") == "inherit" && basis?.Mode == "enabled";
        var key = cabinet?.ProfileKey ?? basis?.ProfileKey;
        var profile = enabled && key is not null ? await reads.ConsultarPerfilConfiguradoAsync(scope, key, token) : null;
        var engine = profile is not null ? await reads.ConsultarMotorConfiguradoAsync(scope, profile.EngineConfigId, token) : null;
        if (!enabled || profile is not null) return policyResolver.Resolve(basis, cabinet, profile, engine);
        var perfilOffice = key is null ? null : await reads.ConsultarPerfilOfficeConfiguradoAsync(scope, key, token);
        var motorOffice = perfilOffice is null ? null : await reads.ConsultarMotorOfficeConfiguradoAsync(scope, perfilOffice.EngineConfigId, token);
        return policyResolver.ResolverPoliticaOffice(basis, cabinet, perfilOffice, motorOffice);
    }

    /// <summary>Proyecta configuración y valores efectivos sin identidad privada de base.</summary>
    /// <param name="cabinet">Gabinete solicitado o nivel base cuando está ausente.</param>
    /// <param name="basis">Política base del mismo ámbito.</param>
    /// <param name="cabinetPolicy">Override del gabinete o null.</param>
    /// <param name="effective">Política efectiva previamente validada.</param>
    /// <returns>Contrato público de política y revisiones.</returns>
    private static StorageProcessingPolicyDto ProyectarPolitica(string cabinet, StorageProcessingPolicy? basis, StorageProcessingPolicy? cabinetPolicy, StorageProcessingEffectivePolicy effective) =>
        new() { Gabinete = cabinet.Length == 0 ? null : cabinet, Mode = cabinet.Length == 0 ? basis?.Mode ?? "disabled" : cabinetPolicy?.Mode ?? "inherit",
            Revision = (cabinet.Length == 0 ? basis : cabinetPolicy)?.Revision ?? 0, EffectiveEnabled = effective.Enabled, EffectivePaused = effective.Paused,
            ProfileKey = effective.ProfileKey, MaxBytes = effective.MaxBytes, MaxPages = effective.MaxPages, BaseRevision = effective.BaseRevision, CabinetRevision = effective.CabinetRevision };

    /// <summary>Proyecta el estado de intención y solo códigos de diagnóstico estructurados.</summary>
    /// <param name="row">Intención persistida del ámbito acreditado.</param>
    /// <returns>Resumen público sin snapshots, leases ni rutas.</returns>
    private static StorageProcessingIntentSummaryDto ProyectarIntencion(StorageProcessingIntent row) =>
        new() { IntentId = row.Id, Gabinete = row.Cabinet, DocumentId = row.DocumentId, Status = row.Status, Revision = row.Revision,
            ContentVersion = row.ContentVersion, ProfileVersion = row.ProfileVersion, ExtractorVersion = row.ExtractorVersion, Attempts = row.Attempts,
            LastErrorCode = row.LastErrorCode is { } code && System.Text.RegularExpressions.Regex.IsMatch(code, @"\A[A-Z0-9_]{1,100}\z") ? code : null,
            CreatedAt = NormalizarFechaUtc(row.CreatedAt), UpdatedAt = NormalizarFechaUtcOpcional(row.UpdatedAt) };

    /// <summary>Construye la referencia pública de una aceptación ya persistida.</summary>
    /// <param name="id">Identidad pública de la operación confirmada.</param>
    /// <param name="status">Estado de aceptación persistido.</param>
    /// <returns>Identidad, estado y URL relativa coherentes.</returns>
    private static StorageProcessingOperationAcceptedDto ProyectarAceptacion(string id, string status) => new() { OperationId = id, Status = status, StatusUrl = Prefix + id };
    /// <summary>Marca como UTC una fecha persistida con el reloj UTC del store, sin desplazar su valor.</summary>
    /// <param name="value">Fecha guardada con el reloj UTC del store.</param>
    /// <returns>Fecha con etiqueta UTC para serialización inequívoca.</returns>
    private static DateTime NormalizarFechaUtc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);
    /// <summary>Marca como UTC una fecha persistida opcional sin desplazar su valor.</summary>
    /// <param name="value">Fecha guardada con el reloj UTC del store.</param>
    /// <returns>Fecha UTC o null cuando no se registró.</returns>
    private static DateTime? NormalizarFechaUtcOpcional(DateTime? value) => value.HasValue ? NormalizarFechaUtc(value.Value) : null;

    /// <summary>Valida los atributos del contrato también cuando se invoca fuera de MVC.</summary>
    /// <param name="request">Petición validada con los campos públicos del caso de uso.</param>
    /// <param name="code">Código público controlado para petición inválida.</param>
    private static void ValidarSolicitud(object request, string code)
    {
        if (request is null || !Validator.TryValidateObject(request, new ValidationContext(request), [], true)) throw new StorageProcessingException(code);
    }
}
