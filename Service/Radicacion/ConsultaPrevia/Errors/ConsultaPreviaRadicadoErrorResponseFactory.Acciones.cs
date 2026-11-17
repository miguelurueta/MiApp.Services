using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;

public sealed partial class ConsultaPreviaRadicadoErrorResponseFactory
{
    private readonly ConditionalWeakTable<object, DatabaseOperationDiagnostics> _diagnosticosAccion = new();

    /// <summary>Proyecta errores de acciones sin cambiar catálogo, significado técnico de message ni diagnósticos de otras operaciones.</summary>
    /// <typeparam name="T">DTO público existente de la acción.</typeparam>
    /// <param name="codigo">Código público del catálogo vigente.</param>
    /// <param name="campo">Campo funcional controlado de validación o persistencia.</param>
    /// <param name="requestId">Correlación que se normaliza antes de responder o registrar.</param>
    /// <param name="operacion">anexar-expediente o relacionar; valores desconocidos no se publican.</param>
    /// <param name="causa">Causa interna principal o portador de diagnóstico y secundarios.</param>
    /// <param name="logger">Logger estructurado; sus fallos se conservan como secundarios sin emitir datos crudos.</param>
    /// <param name="usuarioId">Actor positivo acreditado o nulo cuando no se conoce.</param>
    /// <param name="duracionMs">Tiempo medido de la operación o nulo.</param>
    /// <returns>Fallo compatible con diagnóstico seguro también en Production y causa accesible sólo en memoria.</returns>
    public AppResponses<T> CrearFalloAccionConsultaPrevia<T>(string codigo, string campo, string? requestId,
        string operacion, Exception? causa = null, ILogger? logger = null, long? usuarioId = null, long? duracionMs = null)
    {
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        var descriptor = ConsultaPreviaRadicadoErrorCatalog.Get(codigo);
        var diagnostico = causa is DatabaseOperationDiagnosticException portador ? portador.Diagnostic
            : causa?.Data[typeof(DatabaseOperationDiagnostics)] is DatabaseOperationDiagnostics cancelada ? cancelada
            : new DatabaseOperationDiagnostics();
        if (causa is not null && !diagnostico.Failed) diagnostico.Capture("consulta-previa-accion-frontera", causa);
        var motivo = MotivoResolucionDocumental.FalloConsulta;
        const string prefijo = "consulta-previa-accion-documental-";
        if (diagnostico.Operation.StartsWith(prefijo, StringComparison.Ordinal)
            && Enum.TryParse<MotivoResolucionDocumental>(diagnostico.Operation[prefijo.Length..], out var conocido)
            && Enum.IsDefined(conocido)) motivo = conocido;
        var proyeccion = ErroresResolucionDocumental.CrearFalloResolucionDocumental<object>(motivo,
            correlacion, "resolve-document-identity", diagnostico).meta.Metadata!;
        var etapa = diagnostico.Operation switch
        {
            "consulta-previa-accion-commit" => "commit",
            "consulta-previa-accion-actualizar-documento" or "consulta-previa-accion-insertar-expediente"
                or "consulta-previa-accion-actualizar-expediente" or "consulta-previa-accion-consolidar-relaciones"
                or "consulta-previa-accion-remplazar-relacion" or "consulta-previa-accion-insertar-relacion" => "persistence",
            "consulta-previa-accion-dispose-transaccion" or "consulta-previa-accion-dispose-conexion" => "cleanup",
            "consulta-previa-accion-cancelacion" => "cancellation",
            _ => motivo == MotivoResolucionDocumental.FalloConsulta ? "lookup" : "validation"
        };
        if (causa is null && !diagnostico.Failed && descriptor.Type is "Validation" or "Business" or "Security")
        {
            etapa = "validation"; proyeccion["TechnicalCode"] = "VALIDACION_" + descriptor.Code;
            proyeccion["TechnicalDetail"] = descriptor.TechnicalMessage;
        }
        if (motivo == MotivoResolucionDocumental.FalloConsulta)
        {
            if (!Equals(proyeccion["TechnicalCode"], "DOCUMENTAL_CONSULTA_TIMEOUT"))
            {
                var actual = diagnostico.Cause;
                for (var profundidad = 0; actual is not null && profundidad < 8; profundidad++, actual = actual.InnerException)
                {
                    if (actual is MySql.Data.MySqlClient.MySqlException proveedor)
                    {
                        proyeccion["TechnicalCode"] = "MYSQL_" + proveedor.Number;
                        break;
                    }
                }
            }
            proyeccion["TechnicalDetail"] = etapa switch
            {
                "persistence" => diagnostico.Cause is null
                    ? "La escritura falló sin una causa técnica disponible."
                    : "El proveedor no pudo completar la escritura documental.",
                "commit" => "No se pudo acreditar el resultado del commit; comprobar el estado persistido antes de reintentar.",
                "cleanup" when diagnostico.CommitConfirmed => "La transacción se confirmó, pero no se completó la liberación de recursos.",
                "cleanup" => "No se completó la liberación de los recursos de la operación.",
                "cancellation" => "La solicitud se canceló antes de acreditar una confirmación de la operación.",
                _ => proyeccion["TechnicalDetail"]
            };
        }
        var respuesta = FromDescriptor<T>(descriptor,
            campo is "request" or "claims" or "radicadoOrigen" or "radicadoDestino" or "idRadicacionTemporal" or "expedienteOrigen"
                or "modo" or "tipoRelacion" or "defaulalias" or "usuarioid" or "permisos" or "repository" or "unexpected" ? campo : "request", correlacion);
        respuesta.meta.Metadata = new Dictionary<string, object?>
        {
            ["Stage"] = etapa,
            ["Operation"] = "consulta-previa." + (operacion is "anexar-expediente" or "relacionar" ? operacion : "accion"),
            ["TechnicalCode"] = proyeccion["TechnicalCode"], ["TechnicalDetail"] = proyeccion["TechnicalDetail"]
        };
        if (!diagnostico.Failed) diagnostico.Capture("consulta-previa-accion-fallo-controlado", null);
        RegistrarEventoAccionSeguro(respuesta, diagnostico, logger, usuarioId, duracionMs);
        _diagnosticosAccion.Add(respuesta, diagnostico);
        return respuesta;
    }

    /// <summary>Completa validaciones heredadas o registra éxito sin ocultar fallos secundarios del logger.</summary>
    /// <typeparam name="T">Contrato público original de la acción.</typeparam>
    /// <param name="respuesta">Resultado existente sin serializar su diagnóstico interno.</param>
    /// <param name="requestId">Correlación HTTP del recorrido.</param>
    /// <param name="operacion">Nombre permitido de una de las dos acciones.</param>
    /// <param name="logger">Registro estructurado opcional.</param>
    /// <param name="usuarioId">Actor acreditado, cuando existe.</param>
    /// <param name="duracionMs">Tiempo realmente observado de la operación.</param>
    /// <returns>Resultado compatible enriquecido sólo cuando corresponde a este scope.</returns>
    public AppResponses<T> CompletarDiagnosticoAccionConsultaPrevia<T>(AppResponses<T> respuesta, string requestId,
        string operacion, ILogger? logger = null, long? usuarioId = null, long? duracionMs = null)
    {
        if (_diagnosticosAccion.TryGetValue(respuesta, out _)) return respuesta;
        if (respuesta.success)
        {
            var diagnostico = new DatabaseOperationDiagnostics();
            RegistrarEventoAccionSeguro(respuesta, diagnostico, logger, usuarioId, duracionMs);
            _diagnosticosAccion.Add(respuesta, diagnostico);
            return respuesta;
        }
        var error = respuesta.errors?.OfType<AppError>().FirstOrDefault();
        return CrearFalloAccionConsultaPrevia<T>(error?.Code ?? ConsultaPreviaRadicadoErrorCatalog.RelacionUnexpected,
            error?.Field ?? "request", requestId, operacion, logger: logger, usuarioId: usuarioId, duracionMs: duracionMs);
    }

    /// <summary>Recupera causa y secundarios de una respuesta propia sin adjuntarlos a su JSON ni al log.</summary>
    /// <param name="respuesta">Objeto creado por esta fábrica durante el scope actual.</param>
    /// <returns>Portador interno de fallo o nulo cuando la operación no tiene diagnóstico de error.</returns>
    public DatabaseOperationDiagnosticException? ObtenerDiagnosticoAccionConsultaPrevia(object respuesta)
        => _diagnosticosAccion.TryGetValue(respuesta, out var diagnostico) && diagnostico.Failed
            ? new DatabaseOperationDiagnosticException(diagnostico) : null;

    /// <summary>Registra únicamente campos controlados de resultado/correlación y conserva fallos del destino de logs.</summary>
    /// <typeparam name="T">Tipo de respuesta, cuyo contenido documental no se registra.</typeparam>
    /// <param name="respuesta">Resultado con catálogo y correlación seguros.</param>
    /// <param name="diagnostico">Portador interno donde se conservan fallos secundarios.</param>
    /// <param name="logger">Destino de logs que puede fallar.</param>
    /// <param name="usuarioId">Actor positivo acreditado o nulo.</param>
    /// <param name="duracionMs">Duración medida o nula; no se inventa.</param>
    private static void RegistrarEventoAccionSeguro<T>(AppResponses<T> respuesta, DatabaseOperationDiagnostics diagnostico,
        ILogger? logger, long? usuarioId, long? duracionMs)
    {
        var meta = respuesta.meta;
        try
        {
            logger?.Log(respuesta.success ? LogLevel.Information : LogLevel.Warning,
                "ConsultaPrevia accion resultado. requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
                ErroresResolucionDocumental.NormalizarCorrelacionDocumental(meta?.RequestId),
                meta?.Metadata?.GetValueOrDefault("Stage") ?? "complete", meta?.Metadata?.GetValueOrDefault("Operation") ?? "consulta-previa.accion",
                respuesta.success ? null : respuesta.errors?.OfType<AppError>().FirstOrDefault()?.Code,
                meta?.Status, duracionMs is >= 0 ? duracionMs : null, usuarioId is > 0 ? usuarioId : null);
        }
        catch (Exception secundaria) { diagnostico.CaptureSecondary("consulta-previa-accion-logging", secundaria); }
    }
}
