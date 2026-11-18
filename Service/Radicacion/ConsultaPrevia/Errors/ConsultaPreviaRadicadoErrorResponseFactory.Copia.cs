using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;

namespace MiApp.Services.Service.Radicacion.ConsultaPrevia.Errors;

public sealed partial class ConsultaPreviaRadicadoErrorResponseFactory
{
    private readonly ConditionalWeakTable<object, DatabaseOperationDiagnostics> _diagnosticosCopia = new();

    /// <summary>Proyecta fallos de copia con catálogo compatible, causa interna y diagnóstico controlado en Production.</summary>
    /// <typeparam name="T">Contrato público de la operación existente.</typeparam>
    /// <param name="codigo">Código funcional del catálogo de Consulta Previa.</param>
    /// <param name="campo">Campo controlado que originó el rechazo.</param>
    /// <param name="requestId">Correlación que se valida antes de responder y registrar.</param>
    /// <param name="causa">Causa principal o portador existente; nunca se serializa ni registra en crudo.</param>
    /// <param name="metaOrigen">Metadata controlada de una dependencia de lectura.</param>
    /// <param name="logger">Logger opcional; sus errores se conservan como secundarios.</param>
    /// <param name="usuarioId">Actor positivo acreditado o nulo.</param>
    /// <param name="duracionMs">Duración medida o nula.</param>
    /// <returns>Fallo que conserva Code, UserMessage, message y resolución HTTP del catálogo.</returns>
    public AppResponses<T> CrearFalloCopiaConsultaPrevia<T>(string codigo, string campo, string? requestId,
        Exception? causa = null, AppMeta? metaOrigen = null, ILogger? logger = null, long? usuarioId = null, long? duracionMs = null)
    {
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        var descriptor = ConsultaPreviaRadicadoErrorCatalog.Get(codigo);
        var diagnostico = causa is DatabaseOperationDiagnosticException fallo ? fallo.Diagnostic : new DatabaseOperationDiagnostics();
        if (causa is not null && causa is not DatabaseOperationDiagnosticException)
            diagnostico.Capture("consulta-previa-copia-frontera", causa);
        var metadata = ProyectarDiagnosticoLecturaConsultaPrevia(diagnostico, metaOrigen, correlacion, "copiar-datos");
        metadata["Operation"] = "consulta-previa.copiar-datos";
        if (diagnostico.Operation == "consulta-previa-copia-frontera")
        {
            metadata["Stage"] = "preparation";
            metadata["TechnicalDetail"] = "No fue posible preparar la copia por una causa técnica en la frontera de la operación.";
        }

        if (causa is null && metaOrigen?.Metadata is null && descriptor.Type is "Validation" or "Business" or "Security")
        {
            metadata["Stage"] = "validation";
            metadata["TechnicalCode"] = "VALIDACION_" + descriptor.Code;
            metadata["TechnicalDetail"] = descriptor.TechnicalMessage;
        }
        var respuesta = FromDescriptor<T>(descriptor,
            campo is "request" or "radicadoOrigen" or "idPlantillaOrigen" or "idPlantillaDestino" or "tipoDestino" or "modo"
                or "campos" or "dependency" or "repository" or "unexpected" or "defaulalias" or "usuarioid" ? campo : "request", correlacion);
        respuesta.meta.Metadata = metadata;
        if (!diagnostico.Failed) diagnostico.Capture("consulta-previa-copia-fallo-controlado", null);
        RegistrarEventoCopiaSeguro(respuesta, diagnostico, logger, usuarioId, duracionMs);
        _diagnosticosCopia.Add(respuesta, diagnostico);
        return respuesta;
    }

    /// <summary>Completa validaciones heredadas y registra resultados de copia sin alterar el contrato de éxito.</summary>
    /// <typeparam name="T">DTO público existente.</typeparam>
    /// <param name="respuesta">Resultado de copia preparado por la capa correspondiente.</param>
    /// <param name="requestId">Correlación del recorrido HTTP.</param>
    /// <param name="logger">Destino opcional de eventos seguros.</param>
    /// <param name="usuarioId">Actor acreditado cuando se conoce.</param>
    /// <param name="duracionMs">Tiempo observado en milisegundos.</param>
    /// <returns>El mismo éxito o un fallo compatible con diagnóstico seguro.</returns>
    public AppResponses<T> CompletarDiagnosticoCopiaConsultaPrevia<T>(AppResponses<T> respuesta, string requestId,
        ILogger? logger = null, long? usuarioId = null, long? duracionMs = null)
    {
        if (_diagnosticosCopia.TryGetValue(respuesta, out _)) return respuesta;
        if (!respuesta.success)
        {
            var error = respuesta.errors?.OfType<AppError>().FirstOrDefault();
            return CrearFalloCopiaConsultaPrevia<T>(error?.Code ?? ConsultaPreviaRadicadoErrorCatalog.CopiarUnexpected,
                error?.Field ?? "request", requestId, logger: logger, usuarioId: usuarioId, duracionMs: duracionMs);
        }
        var diagnostico = new DatabaseOperationDiagnostics();
        RegistrarEventoCopiaSeguro(respuesta, diagnostico, logger, usuarioId, duracionMs);
        _diagnosticosCopia.Add(respuesta, diagnostico);
        return respuesta;
    }

    /// <summary>Recupera causa y secundarios de una respuesta de copia del mismo scope sin incluirlos en JSON.</summary>
    /// <param name="respuesta">Objeto creado por esta fábrica durante el recorrido.</param>
    /// <returns>Portador interno con diagnóstico fallido o nulo si no existe.</returns>
    public DatabaseOperationDiagnosticException? ObtenerDiagnosticoCopiaConsultaPrevia(object respuesta)
        => _diagnosticosCopia.TryGetValue(respuesta, out var diagnostico) && diagnostico.Failed
            ? new DatabaseOperationDiagnosticException(diagnostico) : null;

    /// <summary>Registra sólo correlación y datos controlados del resultado, conservando errores secundarios del logger.</summary>
    /// <typeparam name="T">Contrato del resultado sin registrar sus datos documentales.</typeparam>
    /// <param name="respuesta">Respuesta con catálogo y correlación seguros.</param>
    /// <param name="diagnostico">Portador interno de causa principal y secundarios.</param>
    /// <param name="logger">Destino opcional del evento estructurado.</param>
    /// <param name="usuarioId">Actor positivo acreditado o nulo.</param>
    /// <param name="duracionMs">Duración medida o nula.</param>
    private static void RegistrarEventoCopiaSeguro<T>(AppResponses<T> respuesta, DatabaseOperationDiagnostics diagnostico,
        ILogger? logger, long? usuarioId, long? duracionMs)
    {
        try
        {
            logger?.Log(respuesta.success ? LogLevel.Information : LogLevel.Warning,
                "ConsultaPrevia copia resultado. requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
                ErroresResolucionDocumental.NormalizarCorrelacionDocumental(respuesta.meta?.RequestId),
                respuesta.meta?.Metadata?.GetValueOrDefault("Stage") ?? "complete", "consulta-previa.copiar-datos",
                respuesta.success ? null : respuesta.errors?.OfType<AppError>().FirstOrDefault()?.Code,
                respuesta.meta?.Status, duracionMs is >= 0 ? duracionMs : null, usuarioId is > 0 ? usuarioId : null);
        }
        catch (Exception secundaria) { diagnostico.CaptureSecondary("consulta-previa-copia-logging", secundaria); }
    }
}
