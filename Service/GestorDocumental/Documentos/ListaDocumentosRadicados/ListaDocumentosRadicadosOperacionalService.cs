using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.DTOs.DTOs.UI.MuiTable;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.ContextoDocumental;
using MiApp.Models.Models.GestorDocumental.EliminarDocumento;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using MiApp.Services.Service.GestorDocumental.ContextoDocumental;
using MiApp.Services.Service.GestorDocumental.EliminarDocumento.Restriction;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

public sealed record OperationalDocumentListExecutionResult(
    int HttpStatus,
    AppResponses<object> Response);

public interface IListaDocumentosRadicadosOperacionalService
{
    Task<OperationalDocumentListExecutionResult> QueryAsync(
        ListaDocumentosRadicadosTreeQueryRequestDto request,
        int usuarioId,
        string defaultDbAlias,
        string? defaultWorkflowDbAlias,
        string usuarioLogin,
        int? usuarioRadicadorId,
        string requestId,
        string ipAddress,
        CancellationToken cancellationToken = default);
}

public static class OperationalDocumentListErrorCatalog
{
    public const string InvalidRequest = "GD_OPERATIONAL_DOCUMENT_LIST_INVALID_REQUEST";
    public const string Forbidden = "GD_OPERATIONAL_DOCUMENT_LIST_FORBIDDEN";
    public const string ContextNotFound = "GD_OPERATIONAL_DOCUMENT_CONTEXT_NOT_FOUND";
    public const string ContextConflict = "GD_OPERATIONAL_DOCUMENT_CONTEXT_CONFLICT";
    public const string ScopeUnsupported = "GD_OPERATIONAL_DOCUMENT_SCOPE_UNSUPPORTED";
    public const string Unexpected = "GD_OPERATIONAL_DOCUMENT_LIST_UNEXPECTED";

    private static readonly IReadOnlyDictionary<string, OperationalDocumentListErrorDescriptor> Descriptors =
        new Dictionary<string, OperationalDocumentListErrorDescriptor>(StringComparer.Ordinal)
        {
            [InvalidRequest] = new(InvalidRequest, 400, "Validation", "request", "La solicitud operacional no es válida."),
            [Forbidden] = new(Forbidden, 403, "Security", "claims", "No tiene acceso a la consulta operacional solicitada."),
            [ContextNotFound] = new(ContextNotFound, 404, "NotFound", "context", "No se encontró el contexto documental solicitado."),
            [ContextConflict] = new(ContextConflict, 409, "Conflict", "context", "El contexto documental es ambiguo o inconsistente."),
            [ScopeUnsupported] = new(ScopeUnsupported, 422, "Business", "DocumentRelationScope", "El alcance documental solicitado no está soportado."),
            [Unexpected] = new(Unexpected, 500, "Infrastructure", "query", "No fue posible consultar la lista operacional de documentos.")
        };

    public static OperationalDocumentListErrorDescriptor Resolve(string code) =>
        Descriptors.TryGetValue(code, out var descriptor) ? descriptor : Descriptors[Unexpected];
}

public sealed record OperationalDocumentListErrorDescriptor(
    string Code, int HttpStatus, string Type, string Field, string UserMessage);

public static class OperationalDocumentListErrorResponseFactory
{
    /// <summary>Crea un error del catálogo conservando HTTP y mensajes, con diagnóstico controlado disponible en Production.</summary>
    /// <param name="code">Código estable de la frontera operacional.</param>
    /// <param name="requestId">Correlación de la petición.</param>
    /// <param name="field">Campo controlado del rechazo, si aplica.</param>
    /// <param name="userMessage">Mensaje funcional controlado por el servicio, no texto del proveedor.</param>
    /// <returns>Estado HTTP y envoltorio del catálogo; Create mantiene su nombre por compatibilidad de consumidores.</returns>
    public static OperationalDocumentListExecutionResult Create(
        string code, string requestId, string? field = null, string? userMessage = null)
    {
        var descriptor = OperationalDocumentListErrorCatalog.Resolve(code);
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? "unavailable" : requestId.Trim();
        var safeMessage = string.IsNullOrWhiteSpace(userMessage) ? descriptor.UserMessage : userMessage.Trim();
        var resultado = new OperationalDocumentListExecutionResult(descriptor.HttpStatus, new AppResponses<object>
        {
            success = false,
            message = safeMessage,
            data = null!,
            meta = new AppMeta
            {
                Status = descriptor.HttpStatus >= 500 ? "error" : "rejected",
                RequestId = safeRequestId,
                ResponseVersion = "1.0",
                Total = 0
            },
            errors =
            [
                new AppError
                {
                    Type = descriptor.Type,
                    Code = descriptor.Code,
                    Field = string.IsNullOrWhiteSpace(field) ? descriptor.Field : field.Trim(),
                    Message = safeMessage,
                    UserMessage = safeMessage
                }
            ]
        });
        DiagnosticoListadoDocumental.CompletarFallo(resultado.Response, safeRequestId,
            descriptor.HttpStatus is 400 or 403 or 422 ? "validate" : descriptor.HttpStatus is 404 or 409 ? "context" : "query");
        return resultado;
    }
}

public sealed class ListaDocumentosRadicadosOperacionalService(
    IListaDocumentosRadicadosRepository repository,
    IContextoDocumentalRadicadoService contextService,
    IStorageDeleteRestrictionPipeline deleteRestrictionPipeline,
    ILogger<ListaDocumentosRadicadosOperacionalService> logger)
    : IListaDocumentosRadicadosOperacionalService
{
    /// <summary>Consulta documentos operacionales y su menú sin transferir permisos de los módulos ejecutores.</summary>
    /// <param name="request">Solicitud normalizada de contexto, filtros y versión del menú.</param>
    /// <param name="usuarioId">Actor de Gestión acreditado desde JWT.</param>
    /// <param name="defaultDbAlias">Alias documental autenticado.</param>
    /// <param name="defaultWorkflowDbAlias">Alias Workflow autenticado cuando aplica.</param>
    /// <param name="usuarioLogin">Login del actor acreditado.</param>
    /// <param name="usuarioRadicadorId">Identidad RA acreditada cuando aplica.</param>
    /// <param name="requestId">Correlación recibida de la frontera HTTP.</param>
    /// <param name="ipAddress">Dirección observada de la petición para la evaluación existente de borrado.</param>
    /// <param name="cancellationToken">Cancelación de las lecturas y evaluaciones existentes.</param>
    /// <returns>Estado HTTP y AppResponses compatibles; el nombre QueryAsync se conserva por contrato de interfaz y consumidores.</returns>
    public async Task<OperationalDocumentListExecutionResult> QueryAsync(
        ListaDocumentosRadicadosTreeQueryRequestDto request,
        int usuarioId,
        string defaultDbAlias,
        string? defaultWorkflowDbAlias,
        string usuarioLogin,
        int? usuarioRadicadorId,
        string requestId,
        string ipAddress,
        CancellationToken cancellationToken = default)
    {
        var stopwatch = Stopwatch.StartNew();
        var safeRequestId = string.IsNullOrWhiteSpace(requestId) ? Guid.NewGuid().ToString("N") : requestId.Trim();
        var etapa = "validate";
        try
        {
            var validation = ValidarYNormalizarConsultaOperacional(
                request, usuarioId, defaultDbAlias, usuarioLogin, safeRequestId);
            if (validation is not null) return validation;

            var origenPorDocumento = ReferenciasListadoDocumental.EsOrigenPorDocumento(request.ResolutionSource);
            var publicSourceModule = origenPorDocumento ? request.ResolutionSource : string.Empty;
            if (origenPorDocumento && !string.Equals(request.SourceModule, publicSourceModule, StringComparison.OrdinalIgnoreCase))
                return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                    "SourceModule", "El módulo no corresponde al origen documental solicitado.", safeRequestId);
            if (!origenPorDocumento && !DeleteSourceModuleCatalog.TryNormalizePublicSource(request.SourceModule, out publicSourceModule))
                return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                    "SourceModule", "El módulo operacional no es válido.", safeRequestId);

            if (string.Equals(request.ResolutionSource, "WORKFLOW", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(publicSourceModule, DeleteSourceModuleCatalog.Workflow, StringComparison.Ordinal))
                return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                    "SourceModule", "El módulo no corresponde al contexto Workflow.", safeRequestId);
            if (string.Equals(request.ResolutionSource, "RADICACION", StringComparison.OrdinalIgnoreCase))
            {
                var isRadicacionSource = string.Equals(
                    publicSourceModule, DeleteSourceModuleCatalog.Radicacion, StringComparison.Ordinal);
                var isLegacyProduccionSource = string.Equals(
                    publicSourceModule, DeleteSourceModuleCatalog.Produccion, StringComparison.Ordinal);
                if (!isRadicacionSource && !isLegacyProduccionSource)
                    return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                        "SourceModule", "El módulo no corresponde al contexto de Radicación.", safeRequestId);

                // PRODUCCION se admite únicamente como entrada transitoria; el
                // contrato público queda normalizado a RADICACION.
                publicSourceModule = DeleteSourceModuleCatalog.Radicacion;
            }

            // El catálogo DELETE existente no define qué orígenes pueden leerse.
            // Si el origen carece de política existente, se conserva CanDelete=false.
            var tienePoliticaEliminacion = DeleteSourceModuleCatalog.TryNormalize(publicSourceModule, out var effectivePolicySourceModule);

            var suppliedCabinet = request.NombreGabinete?.Trim();
            var suppliedField = request.CampoRadicado?.Trim();
            etapa = "context";
            var contextResult = await contextService.ResolveAsync(new ContextoDocumentalRequest(
                request.Radicado, null, request.ResolutionSource, request.Tipo,
                request.IdRutaWorkflow, request.IdTareaWorkflow, usuarioId, defaultDbAlias.Trim(),
                defaultWorkflowDbAlias, safeRequestId, usuarioLogin.Trim(), usuarioRadicadorId,
                request.WorkflowAccessMode, ReferenciasListadoDocumental.CrearReferenciaOrigen(request)), cancellationToken).ConfigureAwait(false);

            if (!contextResult.Success || contextResult.Data is null)
            {
                var fallo = MapContextError(contextResult, safeRequestId);
                if (contextResult.Causa is not null)
                    DiagnosticoListadoDocumental.CompletarFallo(fallo.Response, safeRequestId, "context", contextResult.Causa);
                DiagnosticoListadoDocumental.RegistrarFallo(logger, fallo.Response, usuarioId, stopwatch.ElapsedMilliseconds,
                    OperationalDocumentListErrorCatalog.Unexpected);
                return fallo;
            }

            if ((!string.IsNullOrWhiteSpace(suppliedCabinet) &&
                 !string.Equals(suppliedCabinet, contextResult.Data.NombreGabinete, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrWhiteSpace(suppliedField) &&
                 !ContextoDocumentalPolicyCatalog.IsDocumentRelationField(suppliedField)) ||
                (origenPorDocumento && !string.IsNullOrWhiteSpace(suppliedField)))
                return Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                    "context", "El contexto recibido no coincide con el contexto canónico.", safeRequestId);

            ReferenciasListadoDocumental.AplicarContextoResuelto(request, contextResult.Data);
            request.SourceModule = publicSourceModule;
            request.DocumentRelationScope = ContextoDocumentalPolicyCatalog.DocumentsOnlyScope;

            etapa = "read-rows";
            var repositoryResult = await repository.SolicitaDocumentosRelacionadosAsync(request, defaultDbAlias.Trim())
                .ConfigureAwait(false);
            if (!repositoryResult.success)
            {
                var fallo = Error(500, OperationalDocumentListErrorCatalog.Unexpected,
                    "repository", "No fue posible consultar los documentos.", safeRequestId);
                DiagnosticoListadoDocumental.PropagarFalloRepositorio(fallo.Response, repositoryResult, safeRequestId);
                DiagnosticoListadoDocumental.RegistrarFallo(logger, fallo.Response, usuarioId, stopwatch.ElapsedMilliseconds,
                    OperationalDocumentListErrorCatalog.Unexpected);
                return fallo;
            }

            var sourceRows = repositoryResult.data?.Rows ?? [];
            var capabilities = new Dictionary<long, bool>();
            foreach (var row in sourceRows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!tienePoliticaEliminacion)
                {
                    capabilities[row.ID] = false;
                    continue;
                }
                var restriction = await deleteRestrictionPipeline.EvaluateAsync(new StorageDeleteRestrictionContext
                {
                    IdAlmacen = row.ID,
                    NombreGabinete = request.NombreGabinete,
                    SourceModule = effectivePolicySourceModule,
                    UsuarioId = usuarioId,
                    DefaultDbAlias = defaultDbAlias.Trim(),
                    WorkflowDbAlias = defaultWorkflowDbAlias?.Trim() ?? string.Empty,
                    RequestId = safeRequestId,
                    IpAddress = ipAddress?.Trim() ?? string.Empty,
                    UsuarioLogin = usuarioLogin.Trim().ToUpperInvariant()
                }, cancellationToken).ConfigureAwait(false);
                capabilities[row.ID] = restriction.CanDelete;
            }

            var rows = ListaDocumentosRadicadoService.ProyectarFilasDocumentales(
                sourceRows, request.ViewMode, request.NombreGabinete, publicSourceModule, capabilities);
            ContratoMenuDocumental.AgregarContextoDocumental(request, rows);
            var total = Math.Max(repositoryResult.data?.TotalRecords ?? 0, rows.Count);
            object payload = request.IncludeConfig
                ? ListaDocumentosRadicadoService.ConstruirTablaDocumental(request, rows, total,
                    capabilities.Values.Any(x => x), addActionsAvailable: false)
                : new DynamicUiRowsOnlyDto
                {
                    TableId = string.IsNullOrWhiteSpace(request.TableId)
                        ? "InboxListaDocumentosRadicado"
                        : request.TableId,
                    Rows = rows,
                    Pagination = request.EnablePagination ?? true
                        ? new PaginationDto { Page = request.Page, PageSize = request.PageSize, Total = total }
                        : null
                };

            logger.LogInformation(
                "Operational document list completed requestId={RequestId} usuarioId={UsuarioId} resolutionSource={ResolutionSource} publicSourceModule={PublicSourceModule} effectivePolicySourceModule={EffectivePolicySourceModule} rowCount={RowCount} deletableRows={DeletableRows} durationMs={DurationMs}",
                safeRequestId, usuarioId, request.ResolutionSource, publicSourceModule, effectivePolicySourceModule, rows.Count,
                capabilities.Count(x => x.Value), stopwatch.ElapsedMilliseconds);

            var metadata = new AppMeta
            {
                Status = "success", Total = total, Page = request.Page, PageSize = request.PageSize
            };
            ContratoMenuDocumental.CompletarVersionRespuesta(metadata, request, safeRequestId);
            return new OperationalDocumentListExecutionResult(200, new AppResponses<object>
            {
                success = true,
                message = rows.Count == 0 ? "Sin resultados" : "OK",
                data = payload,
                meta = metadata,
                errors = []
            });
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception)
        {
            var fallo = Error(500, OperationalDocumentListErrorCatalog.Unexpected,
                "query", "No fue posible consultar la lista operacional de documentos.", safeRequestId);
            DiagnosticoListadoDocumental.CompletarFallo(fallo.Response, safeRequestId, etapa, exception);
            DiagnosticoListadoDocumental.RegistrarFallo(logger, fallo.Response, usuarioId, stopwatch.ElapsedMilliseconds,
                OperationalDocumentListErrorCatalog.Unexpected);
            return fallo;
        }
    }

    /// <summary>Valida la consulta y su versión antes de resolver acceso o ejecutar lecturas documentales.</summary>
    /// <param name="request">Petición a normalizar y validar.</param>
    /// <param name="usuarioId">Identidad autenticada de Gestión.</param>
    /// <param name="defaultDbAlias">Alias autenticado de la base documental.</param>
    /// <param name="usuarioLogin">Login acreditado del actor.</param>
    /// <param name="requestId">Correlación segura de la validación.</param>
    /// <returns>Error HTTP catalogado o null cuando puede continuar el recorrido.</returns>
    private static OperationalDocumentListExecutionResult? ValidarYNormalizarConsultaOperacional(
        ListaDocumentosRadicadosTreeQueryRequestDto? request,
        int usuarioId,
        string defaultDbAlias,
        string usuarioLogin,
        string requestId)
    {
        if (request is null || usuarioId <= 0 || string.IsNullOrWhiteSpace(defaultDbAlias) ||
            string.IsNullOrWhiteSpace(usuarioLogin))
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "request", "La solicitud o identidad autenticada no es válida.", requestId);

        if (request.DocumentActionsVersion is not (null or 1 or 2))
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "DocumentActionsVersion", "La versión de acciones solicitada no está soportada.", requestId);

        ReferenciasListadoDocumental.LimpiarAmbitoResuelto(request);
        request.Radicado = request.Radicado?.Trim() ?? string.Empty;
        request.ResolutionSource = request.ResolutionSource?.Trim().ToUpperInvariant() ?? string.Empty;
        request.SourceModule = request.SourceModule?.Trim() ?? string.Empty;
        request.DocumentRelationScope = string.IsNullOrWhiteSpace(request.DocumentRelationScope)
            ? ContextoDocumentalPolicyCatalog.DocumentsOnlyScope
            : request.DocumentRelationScope.Trim();
        request.ViewMode = request.ViewMode?.Trim() ?? string.Empty;
        request.TableId = request.TableId?.Trim() ?? string.Empty;
        request.Tipo = string.IsNullOrWhiteSpace(request.Tipo) ? null : request.Tipo.Trim();
        request.WorkflowAccessMode = string.IsNullOrWhiteSpace(request.WorkflowAccessMode)
            ? null
            : request.WorkflowAccessMode.Trim().ToUpperInvariant();

        if ((!ReferenciasListadoDocumental.EsOrigenPorDocumento(request.ResolutionSource) && string.IsNullOrWhiteSpace(request.Radicado)) || request.Page <= 0 || request.PageSize <= 0 ||
            request.StructuredFilters is null ||
            (!string.Equals(request.ViewMode, "flatDocuments", StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(request.ViewMode, "hierarchical", StringComparison.OrdinalIgnoreCase)) ||
            !ReferenciasListadoDocumental.EsSolicitudDeOrigenValida(request))
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "request", "La solicitud operacional contiene valores inválidos.", requestId);

        if (string.Equals(request.ResolutionSource, "RADICACION", StringComparison.Ordinal) &&
            request.WorkflowAccessMode is not null)
            return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                "WorkflowAccessMode", "WorkflowAccessMode no aplica para RADICACION.", requestId);

        if (string.Equals(request.ResolutionSource, "WORKFLOW", StringComparison.Ordinal))
        {
            request.WorkflowAccessMode ??= WorkflowDocumentAccessModeCatalog.GestionRespuesta;
            if (!WorkflowDocumentAccessModeCatalog.IsSupported(request.WorkflowAccessMode))
                return Error(400, OperationalDocumentListErrorCatalog.InvalidRequest,
                    "WorkflowAccessMode", "WorkflowAccessMode no es válido.", requestId);
        }

        if (!string.Equals(request.DocumentRelationScope,
                ContextoDocumentalPolicyCatalog.DocumentsOnlyScope, StringComparison.OrdinalIgnoreCase))
            return Error(422, OperationalDocumentListErrorCatalog.ScopeUnsupported,
                "DocumentRelationScope", "El alcance documental solicitado no está soportado.", requestId);

        return null;
    }

    private static OperationalDocumentListExecutionResult MapContextError(
        ContextoDocumentalServiceResult result,
        string requestId) => result.HttpStatus switch
        {
            403 => Error(403, OperationalDocumentListErrorCatalog.Forbidden,
                "context", "No tiene acceso al contexto documental solicitado.", requestId),
            404 => Error(404, OperationalDocumentListErrorCatalog.ContextNotFound,
                "context", "No se encontró el contexto documental solicitado.", requestId),
            409 => Error(409, OperationalDocumentListErrorCatalog.ContextConflict,
                "context", "El contexto documental es ambiguo o inconsistente.", requestId),
            _ => Error(result.HttpStatus >= 500 ? 500 : 400,
                result.HttpStatus >= 500 ? OperationalDocumentListErrorCatalog.Unexpected : OperationalDocumentListErrorCatalog.InvalidRequest,
                "context", "No fue posible resolver un contexto documental válido.", requestId)
        };

    private static OperationalDocumentListExecutionResult Error(
        int httpStatus, string code, string field, string userMessage, string requestId)
    {
        var result = OperationalDocumentListErrorResponseFactory.Create(code, requestId, field, userMessage);
        return result.HttpStatus == httpStatus ? result : result with { HttpStatus = httpStatus };
    }
}
