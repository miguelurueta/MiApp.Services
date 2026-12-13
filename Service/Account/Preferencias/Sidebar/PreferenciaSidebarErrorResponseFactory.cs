using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.Account.Preferencias.Sidebar;

/// <summary>Operaciones de la capacidad utilizadas para producir diagnóstico sin texto externo.</summary>
public enum OperacionSidebar { Autenticar, ValidarSolicitud, ResolverPropietario, ConsultarPreferencia, GuardarPreferencia }

/// <summary>Descriptor público estable con estado HTTP efectivo.</summary>
/// <param name="Code">Código funcional del catálogo cerrado.</param>
/// <param name="UserMessage">Mensaje funcional seguro para el usuario.</param>
/// <param name="HttpStatus">Estado HTTP del resultado.</param>
public sealed record PreferenciaSidebarErrorDescriptor(string Code, string UserMessage, int HttpStatus);

/// <summary>Catálogo propio de preferencias sobre el patrón de descriptor existente.</summary>
public static class PreferenciaSidebarErrorCatalog
{
    /// <summary>Resuelve únicamente códigos acordados; un código desconocido permanece como error interno.</summary>
    /// <param name="codigo">Código funcional interno de la capacidad.</param>
    /// <returns>Descriptor seguro; nunca utiliza textos de proveedor o de la solicitud.</returns>
    public static PreferenciaSidebarErrorDescriptor ResolverErrorSidebar(string codigo) => codigo switch
    {
        "SIDEBAR_PREFERENCE_INVALID" => new(codigo, "La solicitud de preferencias no es válida.", 400),
        "SIDEBAR_PREFERENCE_UNAUTHORIZED" => new(codigo, "Debe autenticarse para consultar o guardar sus preferencias.", 401),
        "SIDEBAR_PREFERENCE_FORBIDDEN" => new(codigo, "No se pudo acreditar acceso vigente a sus preferencias.", 403),
        "SIDEBAR_PREFERENCE_CONFLICT" => new(codigo, "La preferencia cambió. Consulte su estado antes de guardar de nuevo.", 409),
        "SIDEBAR_PREFERENCE_UNAVAILABLE" => new(codigo, "La dependencia no está disponible. Consulte el estado antes de repetir un guardado.", 503),
        _ => new("SIDEBAR_PREFERENCE_ERROR", "No se pudo completar la operación. Consulte el estado antes de repetir un guardado.", 500)
    };
}

/// <summary>Proyecta causas en memoria mediante clasificación existente y mensajes permitidos, también en Production.</summary>
public sealed class PreferenciaSidebarErrorResponseFactory
{
    private readonly ILogger<PreferenciaSidebarErrorResponseFactory> _logger;

    /// <summary>Recibe el logger existente para correlacionar errores sin registrar excepciones crudas.</summary>
    /// <param name="logger">Destino de eventos estructurados y sanitizados.</param>
    public PreferenciaSidebarErrorResponseFactory(ILogger<PreferenciaSidebarErrorResponseFactory> logger) => _logger = logger;

    /// <summary>Produce un sobre de error y un evento correlacionado sin copiar mensajes de causa.</summary>
    /// <param name="codigo">Código funcional conocido; null permite clasificar la causa técnica.</param>
    /// <param name="requestId">Correlación generada por servidor, validada antes de usarse.</param>
    /// <param name="operacion">Operación controlada del dominio.</param>
    /// <param name="duracionMs">Tiempo observado del recorrido.</param>
    /// <param name="causa">Causa disponible preservada únicamente en memoria.</param>
    /// <param name="usuarioId">Propietario ya acreditado, cuando se conoce.</param>
    /// <param name="limiteRevision">El rechazo comprobó el límite máximo de revisión.</param>
    /// <returns>Respuesta segura con estado derivable del catálogo y diagnóstico conocido.</returns>
    public AppResponses<PreferenciaSidebarRespuesta?> CrearRespuestaErrorSidebar(string? codigo, string requestId,
        OperacionSidebar operacion, long duracionMs, Exception? causa = null, uint? usuarioId = null, bool limiteRevision = false)
    {
        requestId = ObtenerCorrelacionSidebarSegura(requestId);
        var clasificacion = causa is null ? null : WorkflowTerminationDiagnostics.FromException(causa);
        codigo ??= clasificacion?.Cause is WorkflowFailureCause.Timeout or WorkflowFailureCause.ConnectionUnavailable or WorkflowFailureCause.Concurrency
            ? "SIDEBAR_PREFERENCE_UNAVAILABLE" : "SIDEBAR_PREFERENCE_ERROR";
        var descriptor = PreferenciaSidebarErrorCatalog.ResolverErrorSidebar(codigo);
        var diagnostico = ObtenerDiagnosticoPersistenciaSidebar(causa);
        var etapa = operacion switch { OperacionSidebar.Autenticar => "auth", OperacionSidebar.ValidarSolicitud => "request",
            OperacionSidebar.ResolverPropietario => "identity", OperacionSidebar.ConsultarPreferencia => "read", _ => "transaction" };
        var nombreOperacion = diagnostico?.Operation switch
        {
            "ConsultarPreferenciaSidebar" or "ConsultarCatalogoModulosSidebar" or "ConsultarVinculoDirectoSidebar"
            or "BloquearPropietarioSidebar" or "ConsultarRevisionSidebar" or "InsertarPreferenciaSidebar" or "ActualizarPreferenciaSidebar"
            or "ReleerPreferenciaSidebar" or "AbrirConexionPreferenciaSidebar" or "IniciarTransaccionPreferenciaSidebar"
            or "GuardarParPreferenciaSidebar" or "ConfirmarPreferenciaSidebar" or "LiberarConexionPreferenciaSidebar"
            or "LiberarTransaccionPreferenciaSidebar" => diagnostico.Operation,
            _ => operacion.ToString()
        };
        var metadata = new Dictionary<string, object?> { ["Stage"] = etapa, ["Operation"] = nombreOperacion };
        string? tecnico = clasificacion?.Cause switch
        {
            WorkflowFailureCause.Timeout => "DEPENDENCY_TIMEOUT", WorkflowFailureCause.ConnectionUnavailable => "CONNECTION_UNAVAILABLE",
            WorkflowFailureCause.AccessDenied => "DATABASE_ACCESS_DENIED", WorkflowFailureCause.MissingSchemaObject => "SCHEMA_UNAVAILABLE",
            WorkflowFailureCause.Concurrency => "DATABASE_LOCK_FAILED", WorkflowFailureCause.ForeignKey => "DATABASE_RELATION_REJECTED",
            WorkflowFailureCause.DuplicateKey => "DATABASE_UNIQUENESS_REJECTED", _ => null
        };
        FalloResultadoSidebarException? resultadoFallido = null;
        for (var actual = causa; actual is not null; actual = actual.InnerException)
        {
            if (actual is FalloResultadoSidebarException fallo) resultadoFallido ??= fallo;
            if (actual is SecurityTokenExpiredException) tecnico = "TOKEN_EXPIRED";
        }
        if (resultadoFallido is not null)
        {
            tecnico ??= "DATABASE_RESULT_NOT_ACCREDITED";
            metadata["EngineErrorCode"] = resultadoFallido.CodigoResultado;
            if (resultadoFallido.FilasAfectadas.HasValue) metadata["AffectedRows"] = resultadoFallido.FilasAfectadas.Value;
        }
        if (tecnico is not null) metadata["TechnicalCode"] = tecnico;
        var mensaje = limiteRevision ? "Se alcanzó el máximo de versiones de esta preferencia; no repita el guardado automáticamente." : descriptor.UserMessage;
        var detalle = causa is null ? mensaje : tecnico switch
        {
            "DEPENDENCY_TIMEOUT" => "Se agotó el tiempo de espera de la dependencia.",
            "CONNECTION_UNAVAILABLE" => "No se pudo establecer o mantener la conexión requerida.",
            "DATABASE_ACCESS_DENIED" => "La base de datos rechazó el acceso requerido.",
            "SCHEMA_UNAVAILABLE" => "No está disponible un objeto de esquema requerido.",
            "DATABASE_LOCK_FAILED" => "No se pudo completar el bloqueo transaccional requerido.",
            "DATABASE_RESULT_NOT_ACCREDITED" => "El resultado de la dependencia no acredita la lectura o escritura requerida.",
            "TOKEN_EXPIRED" => "La autenticación recibida ha expirado.",
            _ => "No se completó la operación indicada; no se dispone de una causa pública más precisa."
        };
        // Los únicos textos candidatos ya pertenecen a esta lista controlada: sanitizar precede al truncado.
        metadata["TechnicalDetail"] = detalle.Length > 300 ? detalle[..300] : detalle;
        if (diagnostico is not null)
        {
            metadata["CommitAttempted"] = diagnostico.CommitAttempted;
            metadata["CommitConfirmed"] = diagnostico.CommitConfirmed;
            if (diagnostico.Secondary.Any(e => e.Operation == "RevertirPreferenciaSidebar"))
            {
                metadata["RollbackFailed"] = true;
                metadata["SecondaryTechnicalCode"] = "ROLLBACK_NOT_CONFIRMED";
                metadata["SecondaryTechnicalDetail"] = "No se pudo confirmar la reversión; consulte el estado antes de repetir.";
            }
        }
        var estadoMeta = descriptor.HttpStatus >= 500 ? "error" : "rejected";
        _logger.LogWarning("Sidebar requestId={requestId} stage={stage} operation={operation} errorCode={errorCode} metaStatus={metaStatus} durationMs={durationMs} usuarioId={usuarioId}",
            requestId, etapa, nombreOperacion, descriptor.Code, estadoMeta, duracionMs, usuarioId);
        return new() { success = false, message = descriptor.Code, data = null,
            errors = [new AppError { Type = descriptor.HttpStatus >= 500 ? "Technical" : "Business", Code = descriptor.Code, UserMessage = mensaje, Message = mensaje }],
            meta = new() { RequestId = requestId, Status = estadoMeta, Metadata = metadata } };
    }

    /// <summary>Determina el estado efectivo exclusivamente desde el resultado y catálogo acordado.</summary>
    /// <param name="respuesta">Sobre del caso de uso o error de frontera.</param>
    /// <returns>200 por éxito o estado funcional conocido; desconocidos producen 500.</returns>
    public static int ObtenerEstadoHttpSidebar(AppResponses<PreferenciaSidebarRespuesta?> respuesta) =>
        respuesta.success ? 200 : PreferenciaSidebarErrorCatalog.ResolverErrorSidebar(respuesta.message).HttpStatus;

    /// <summary>Conserva una correlación acotada de servidor o genera una segura, sin copiar texto arbitrario.</summary>
    /// <param name="requestId">Identificador candidato de la petición actual.</param>
    /// <returns>Identificador sin datos externos no permitidos.</returns>
    public static string ObtenerCorrelacionSidebarSegura(string? requestId) => requestId is not null && requestId.Length is > 0 and <= 100
        && Regex.IsMatch(requestId, "\\A[A-Za-z0-9:_-]+\\z") ? requestId : Guid.NewGuid().ToString("N");

    /// <summary>Encuentra diagnóstico preservado sin recorrer ni publicar las causas secundarias.</summary>
    /// <param name="causa">Cadena de excepciones de la operación actual.</param>
    /// <returns>Diagnóstico principal disponible o null; los mensajes permanecen internos.</returns>
    private static DatabaseOperationDiagnostics? ObtenerDiagnosticoPersistenciaSidebar(Exception? causa)
    {
        for (var actual = causa; actual is not null; actual = actual.InnerException)
            if (actual is DatabaseOperationDiagnosticException fallo) return fallo.Diagnostic;
        return null;
    }
}
