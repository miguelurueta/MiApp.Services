using MiApp.DTOs.DTOs.GestorDocumental.ContextoDocumental;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Repository.Repositorio.GestorDocumental.ContextoDocumental;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using MiApp.Services.Service.Workflow.BandejaCorrespondencia;
using MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

namespace MiApp.Services.Service.GestorDocumental.ContextoDocumental;

/// <summary>Contexto interno acreditado de la ejecución y referencias técnicas, sin permisos de acciones del cliente.</summary>
/// <param name="Radicado">Relación WF/RA; vacío en los orígenes por documento.</param>
/// <param name="SourceModule">Modo CONSULTA cuando corresponde, sin autoridad de ejecución.</param>
/// <param name="ResolutionSource">Nombre del resolutor seleccionado.</param>
/// <param name="Tipo">Tipo de radicado RA cuando aplica.</param>
/// <param name="IdRutaWorkflow">Ruta Workflow cuando aplica.</param>
/// <param name="IdTareaWorkflow">Tarea Workflow cuando aplica.</param>
/// <param name="UsuarioId">Actor autenticado de Gestión.</param>
/// <param name="DefaultAlias">Alias documental acreditado.</param>
/// <param name="DefaultWorkflowAlias">Alias Workflow acreditado cuando aplica.</param>
/// <param name="RequestId">Correlación de esta ejecución.</param>
/// <param name="UsuarioLogin">Login acreditado, sin origen en el body.</param>
/// <param name="UsuarioRadicadorId">Identidad RA acreditada cuando aplica.</param>
/// <param name="WorkflowAccessMode">Recorrido Workflow vigente.</param>
/// <param name="ReferenciaOrigen">Referencias PR/DA/MIG a contrastar con persistencia.</param>
public sealed record ContextoDocumentalRequest(
    string Radicado, string? SourceModule, string? ResolutionSource, string? Tipo,
    int? IdRutaWorkflow, int? IdTareaWorkflow, int UsuarioId, string DefaultAlias,
    string? DefaultWorkflowAlias, string RequestId, string? UsuarioLogin = null,
    int? UsuarioRadicadorId = null, string? WorkflowAccessMode = null,
    ReferenciaOrigenDocumental? ReferenciaOrigen = null);

public static class WorkflowDocumentAccessModeCatalog
{
    public const string GestionRespuesta = "GESTION_RESPUESTA";
    public const string WorkflowInbox = "WORKFLOW_INBOX";

    public static bool IsSupported(string? value) =>
        string.Equals(value, GestionRespuesta, StringComparison.Ordinal) ||
        string.Equals(value, WorkflowInbox, StringComparison.Ordinal);
}

/// <summary>Resultado interno del contexto con causa opcional excluida de JSON, conservando el contrato funcional previo.</summary>
/// <param name="Success">Indica contexto único resuelto.</param>
/// <param name="HttpStatus">Estado funcional del catálogo existente.</param>
/// <param name="Code">Código público compatible de resultado.</param>
/// <param name="Data">Referencias técnicas del contexto cuando existe.</param>
/// <param name="Causa">Causa conservada en memoria para el diagnóstico de las fachadas; nunca se serializa.</param>
public sealed record ContextoDocumentalServiceResult(
    bool Success, int HttpStatus, string Code, ContextoDocumentalRadicadoDto? Data,
    [property: System.Text.Json.Serialization.JsonIgnore] Exception? Causa = null);

public interface IContextoDocumentalRadicadoService
{
    Task<ContextoDocumentalServiceResult> ResolveAsync(
        ContextoDocumentalRequest request, CancellationToken cancellationToken);
}

public interface IContextoDocumentalResolver
{
    ContextoDocumentalResolutionSource Source { get; }
    Task<ContextoDocumentalQueryResult> ResolveAsync(
        ContextoDocumentalRequest request, CancellationToken cancellationToken);
}

public static class ContextoDocumentalErrorCatalog
{
    public const string InvalidRequest = "GD_DOCUMENT_CONTEXT_INVALID_REQUEST";
    public const string SourceInvalid = "GD_DOCUMENT_CONTEXT_SOURCE_INVALID";
    public const string NotFound = "GD_DOCUMENT_CONTEXT_NOT_FOUND";
    public const string Forbidden = "GD_DOCUMENT_CONTEXT_FORBIDDEN";
    public const string Ambiguous = "GD_DOCUMENT_CONTEXT_AMBIGUOUS";
    public const string WorkflowMismatch = "GD_DOCUMENT_CONTEXT_WORKFLOW_MISMATCH";
    public const string ConfigurationInvalid = "GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID";
    public const string Unexpected = "GD_DOCUMENT_CONTEXT_UNEXPECTED";
}

/// <summary>Resuelve el contexto técnico y conserva las validaciones existentes de los recorridos WF/RA.</summary>
/// <param name="resolvers">Resolutores únicos registrados por origen, sin ejecutores de acciones.</param>
/// <param name="logger">Registro seguro de etapas y resultado de resolución.</param>
public sealed class ContextoDocumentalRadicadoService(
    IEnumerable<IContextoDocumentalResolver> resolvers,
    ILogger<ContextoDocumentalRadicadoService> logger) : IContextoDocumentalRadicadoService
{
    private readonly IReadOnlyDictionary<ContextoDocumentalResolutionSource, IContextoDocumentalResolver> _resolvers =
        resolvers.GroupBy(x => x.Source).ToDictionary(
            x => x.Key,
            x => x.Count() == 1 ? x.Single() : throw new InvalidOperationException($"Duplicate resolver: {x.Key}"));

    /// <summary>Valida referencias de origen y proyecta el contexto persistido para el listado compartido.</summary>
    /// <param name="request">Actor/alias acreditados y referencias técnicas por discriminante.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas de contexto.</param>
    /// <returns>Contexto único o error compatible; fallos nuevos preservan su causa hasta la frontera del listado.</returns>
    /// <remarks>ResolveAsync conserva el nombre impuesto por la interfaz pública y sus consumidores.</remarks>
    public async Task<ContextoDocumentalServiceResult> ResolveAsync(
        ContextoDocumentalRequest request, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        var requestId = string.IsNullOrWhiteSpace(request?.RequestId) ? "unavailable" : request.RequestId;
        var radicadoHash = HashRadicado(request?.Radicado);

        if (request is null || request.UsuarioId <= 0 ||
            string.IsNullOrWhiteSpace(request.DefaultAlias))
            return ValidationError(requestId, request?.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest);
        if (!string.IsNullOrWhiteSpace(request.SourceModule) &&
            !string.Equals(request.SourceModule.Trim(), ContextoDocumentalPolicyCatalog.ConsultaSourceModule,
                StringComparison.OrdinalIgnoreCase))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.SourceInvalid);
        if (!Enum.TryParse<ContextoDocumentalResolutionSource>(request.ResolutionSource, true, out var source) ||
            !Enum.IsDefined(source) || !string.Equals(source.ToString(), request.ResolutionSource?.Trim(), StringComparison.OrdinalIgnoreCase) ||
            !_resolvers.TryGetValue(source, out var resolver))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.SourceInvalid);

        if ((source is ContextoDocumentalResolutionSource.Radicacion or ContextoDocumentalResolutionSource.Workflow) &&
            (string.IsNullOrWhiteSpace(request.Radicado) || request.ReferenciaOrigen is not null))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);
        if (ReferenciasListadoDocumental.EsOrigenPorDocumento(request.ResolutionSource) &&
            (!ReferenciasListadoDocumental.SonReferenciasValidas(source, request.ReferenciaOrigen) ||
             !string.IsNullOrWhiteSpace(request.Radicado) || request.Tipo is not null ||
             request.IdRutaWorkflow.HasValue || request.IdTareaWorkflow.HasValue || request.WorkflowAccessMode is not null))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);

        if (source == ContextoDocumentalResolutionSource.Radicacion &&
            (request.IdRutaWorkflow.HasValue || request.IdTareaWorkflow.HasValue))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);
        if (source == ContextoDocumentalResolutionSource.Radicacion && request.UsuarioRadicadorId is null or <= 0)
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);
        if (source == ContextoDocumentalResolutionSource.Workflow &&
            (!string.IsNullOrWhiteSpace(request.Tipo) || request.IdRutaWorkflow is null or <= 0 ||
             request.IdTareaWorkflow is null or <= 0 || string.IsNullOrWhiteSpace(request.DefaultWorkflowAlias) ||
             string.IsNullOrWhiteSpace(request.UsuarioLogin)))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);
        if (source == ContextoDocumentalResolutionSource.Radicacion && request.Tipo is not null &&
            !new[] { "entrante", "saliente" }.Contains(request.Tipo.Trim(), StringComparer.OrdinalIgnoreCase))
            return ValidationError(requestId, request.UsuarioId, radicadoHash, stopwatch,
                ContextoDocumentalErrorCatalog.InvalidRequest, source);

        try
        {
            logger.LogInformation(
                "Contexto documental resolve start requestId={RequestId} usuarioId={UsuarioId} resolver={Resolver} radicadoHash={RadicadoHash} tipo={Tipo} idRutaWorkflow={IdRutaWorkflow} idTareaWorkflow={IdTareaWorkflow} stage={Stage}",
                requestId, request.UsuarioId, source, radicadoHash, request.Tipo,
                request.IdRutaWorkflow, request.IdTareaWorkflow, "resolve");
            var result = await resolver.ResolveAsync(request, cancellationToken).ConfigureAwait(false);
            if (result.Status != ContextoDocumentalQueryStatus.Ready)
            {
                var failure = result.Status switch
                {
                    ContextoDocumentalQueryStatus.NotFound => Error(404, ContextoDocumentalErrorCatalog.NotFound),
                    ContextoDocumentalQueryStatus.Forbidden => Error(403, ContextoDocumentalErrorCatalog.Forbidden),
                    ContextoDocumentalQueryStatus.Ambiguous => Error(409, ContextoDocumentalErrorCatalog.Ambiguous),
                    ContextoDocumentalQueryStatus.WorkflowMismatch => Error(409, ContextoDocumentalErrorCatalog.WorkflowMismatch),
                    _ => Error(500, ContextoDocumentalErrorCatalog.ConfigurationInvalid)
                };
                logger.LogWarning(
                    "Contexto documental resolve rejected requestId={RequestId} usuarioId={UsuarioId} resolver={Resolver} radicadoHash={RadicadoHash} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode} httpStatus={HttpStatus} candidateCount={CandidateCount}",
                    requestId, request.UsuarioId, source, radicadoHash, "resolve", stopwatch.ElapsedMilliseconds,
                    failure.Code, failure.HttpStatus, result.Candidates.Count);
                return failure with { Causa = result.Causa };
            }
            var candidate = result.Candidates.First();
            var success = new ContextoDocumentalServiceResult(true, 200, string.Empty, new ContextoDocumentalRadicadoDto
            {
                Radicado = candidate.Radicado, Tipo = candidate.Tipo, NombreGabinete = candidate.NombreGabinete,
                SourceModule = ContextoDocumentalPolicyCatalog.ConsultaSourceModule,
                CodigoImpl = ContextoDocumentalPolicyCatalog.ConsultaImplementationCode,
                NombreModulo = ContextoDocumentalPolicyCatalog.ConsultaModuleName,
                CampoRadicado = candidate.CampoRadicado,
                DocumentRelationScope = ContextoDocumentalPolicyCatalog.DocumentsOnlyScope,
                IdTareaWorkflow = candidate.IdTareaWorkflow, BusinessKey = candidate.BusinessKey,
                IdDocumento = candidate.ReferenciaOrigen?.IdDocumento,
                IdExpediente = candidate.ReferenciaOrigen?.IdExpediente,
                IdRegistroProduccionDocumental = candidate.ReferenciaOrigen?.IdRegistroProduccionDocumental,
                IdRegistroMigracion = candidate.ReferenciaOrigen?.IdRegistroMigracion,
                CamposGabinete = candidate.CamposGabinete
            });
            logger.LogInformation(
                "Contexto documental resolve success requestId={RequestId} usuarioId={UsuarioId} resolver={Resolver} radicadoHash={RadicadoHash} stage={Stage} durationMs={DurationMs} metaStatus={MetaStatus} candidateCount={CandidateCount}",
                requestId, request.UsuarioId, source, radicadoHash, "complete", stopwatch.ElapsedMilliseconds,
                "ok", result.Candidates.Count);
            return success;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            // El resultado interno conserva la cadena; cada fachada mantiene su HTTP/código/mensaje existentes.
            logger.LogError(
                "Contexto documental resolve failed requestId={RequestId} usuarioId={UsuarioId} resolver={Resolver} radicadoHash={RadicadoHash} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode}",
                requestId, request.UsuarioId, source, radicadoHash, "resolve", stopwatch.ElapsedMilliseconds,
                ContextoDocumentalErrorCatalog.Unexpected);
            return new(false, 500, ContextoDocumentalErrorCatalog.Unexpected, null, exception);
        }
    }

    private static ContextoDocumentalServiceResult Error(int status, string code) => new(false, status, code, null);

    private ContextoDocumentalServiceResult ValidationError(string requestId, int? usuarioId, string radicadoHash,
        Stopwatch stopwatch, string code, ContextoDocumentalResolutionSource? source = null)
    {
        logger.LogWarning(
            "Contexto documental validation rejected requestId={RequestId} usuarioId={UsuarioId} resolver={Resolver} radicadoHash={RadicadoHash} stage={Stage} durationMs={DurationMs} errorCode={ErrorCode} httpStatus={HttpStatus}",
            requestId, usuarioId, source?.ToString() ?? "invalid", radicadoHash, "validation",
            stopwatch.ElapsedMilliseconds, code, 400);
        return Error(400, code);
    }

    private static string HashRadicado(string? radicado)
    {
        if (string.IsNullOrWhiteSpace(radicado)) return "missing";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(radicado.Trim())))[..12];
    }
}

public sealed class RadicacionContextResolver(IContextoDocumentalRepository repository) : IContextoDocumentalResolver
{
    public ContextoDocumentalResolutionSource Source => ContextoDocumentalResolutionSource.Radicacion;
    public async Task<ContextoDocumentalQueryResult> ResolveAsync(ContextoDocumentalRequest request, CancellationToken cancellationToken)
    {
        var result = await repository.ResolveRadicacionAsync(
            request.Radicado, request.Tipo, request.DefaultAlias, cancellationToken,
            request.UsuarioRadicadorId!.Value);
        if (result.Status != ContextoDocumentalQueryStatus.Ready) return result;
        var candidates = result.Candidates
            .GroupBy(candidate => $"{candidate.Radicado}|{candidate.Tipo}|{candidate.NombreGabinete}|{candidate.IdTareaWorkflow}",
                StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
        var resolved = new List<ContextoDocumentalCandidate>(candidates.Length);
        foreach (var candidate in candidates)
        {
            var hasRelationField = await repository.HasDocumentRelationFieldAsync(
                candidate.NombreGabinete, request.DefaultAlias, cancellationToken);
            if (!hasRelationField) return new(ContextoDocumentalQueryStatus.InvalidConfiguration, []);
            resolved.Add(new ContextoDocumentalCandidate { Radicado = candidate.Radicado, Tipo = candidate.Tipo,
                NombreGabinete = candidate.NombreGabinete,
                CampoRadicado = ContextoDocumentalPolicyCatalog.DocumentRelationField,
                IdTareaWorkflow = candidate.IdTareaWorkflow, BusinessKey = candidate.BusinessKey });
        }
        return new(ContextoDocumentalQueryStatus.Ready, resolved);
    }
}

public sealed class WorkflowContextResolver(
    IContextoDocumentalRepository repository,
    IWorkflowInboxContextResolverService identityResolver,
    ILogger<WorkflowContextResolver> logger) : IContextoDocumentalResolver
{
    public ContextoDocumentalResolutionSource Source => ContextoDocumentalResolutionSource.Workflow;
    /// <summary>Acredita identidad, ruta, actividad y asignación directa antes de resolver el gabinete Workflow.</summary>
    /// <param name="request">Actor, aliases y referencias internas acreditadas del servidor.</param>
    /// <param name="cancellationToken">Cancelación de lecturas que la dependencia admite.</param>
    /// <returns>Contexto de gabinete o rechazo compatible con causa disponible excluida de JSON.</returns>
    /// <remarks>ResolveAsync implementa IContextoDocumentalResolver; se mantiene el contrato compatible, excepción LEG-07.</remarks>
    public async Task<ContextoDocumentalQueryResult> ResolveAsync(
        ContextoDocumentalRequest request, CancellationToken cancellationToken)
    {
        var identity = await identityResolver.ResolveAsync(request.UsuarioId).ConfigureAwait(false);
        if (!identity.success || identity.data is null)
            return Deny(request, "workflow_identity_not_resolved") with { Causa = (identity as ResultadoIdentidadWorkflow)?.Causa };

        if (identity.data.IdRutaWorkflow != request.IdRutaWorkflow)
            return Deny(request, "route_not_authorized");

        var taskResult = await repository.ResolveWorkflowTaskAsync(
            request.Radicado, request.IdRutaWorkflow!.Value, request.IdTareaWorkflow!.Value,
            request.DefaultWorkflowAlias!, cancellationToken).ConfigureAwait(false);
        if (taskResult.Status != ContextoDocumentalQueryStatus.Ready)
            return new(taskResult.Status, []);
        if (!string.Equals(taskResult.RouteName, identity.data.NombreRuta, StringComparison.OrdinalIgnoreCase))
            return Deny(request, "route_name_mismatch");

        var task = taskResult.Tasks.Single();
        var commonOperationalState = task.FechaSeleccion is null && task.FechaFin is null &&
            task.EstadoTarea == 0 && task.EstadoActividadModuloRadicado == 0 &&
            task.IdActividad == identity.data.IdActividad;
        var moduleOperationalState = string.Equals(request.WorkflowAccessMode,
                WorkflowDocumentAccessModeCatalog.GestionRespuesta, StringComparison.Ordinal)
            ? task.EstadoModuloRadicado == 1
            : string.Equals(task.TipoActividad, "ENLASE", StringComparison.OrdinalIgnoreCase) ||
              task.EstadoModuloRadicado == 0;
        var activeAndOperational = commonOperationalState && moduleOperationalState;
        if (!activeAndOperational)
            return Deny(request, "task_not_active_or_not_in_activity");

        var directAssignment = task.IdUsuarioWorkflow == identity.data.IdUsuarioWorkflow;
        var allowed = directAssignment;
        if (!allowed)
            return Deny(request, directAssignment ? "access_mode_not_supported" :
                task.IdUsuarioWorkflow is null ? "group_task_not_allowed" : "task_assigned_to_another_user");

        return await repository.ResolveWorkflowCabinetAsync(
            task, request.DefaultWorkflowAlias!, request.DefaultAlias, cancellationToken).ConfigureAwait(false);
    }

    private ContextoDocumentalQueryResult Deny(ContextoDocumentalRequest request, string denialReason)
    {
        logger.LogWarning(
            "Workflow document context denied. denialReason={DenialReason} usuarioId={UsuarioId} routeId={RouteId} taskId={TaskId} accessMode={AccessMode}",
            denialReason, request.UsuarioId, request.IdRutaWorkflow, request.IdTareaWorkflow,
            request.WorkflowAccessMode);
        return new(ContextoDocumentalQueryStatus.Forbidden, []);
    }
}
