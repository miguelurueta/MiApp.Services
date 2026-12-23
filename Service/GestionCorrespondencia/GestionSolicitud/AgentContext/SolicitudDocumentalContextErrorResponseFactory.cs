using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionSolicitud.AgentContext;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.DocumentProcessing.IntegracionAlmacenamientoContextoSolicitud;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.GestorDocumental.AlmacenamientoDocumental.Errors;
using MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionSolicitud.AgentContext;

/// <summary>Descriptor de error cerrado, independiente del texto de proveedores.</summary>
/// <param name="Codigo">Código público estable.</param>
/// <param name="Mensaje">Explicación funcional controlada.</param>
/// <param name="EstadoHttp">Estado HTTP efectivo.</param>
public sealed record SolicitudDocumentalErrorDescriptor(string Codigo, string Mensaje, int EstadoHttp);

/// <summary>Catálogo de la nueva API; preserva los códigos GD del resolutor reutilizado.</summary>
public static class SolicitudDocumentalErrorCatalog
{
    /// <summary>Resuelve códigos conocidos sin publicar textos externos como mensaje funcional.</summary>
    /// <param name="codigo">Código controlado de aplicación.</param>
    /// <returns>Descriptor de error o fallo interno para códigos desconocidos.</returns>
    public static SolicitudDocumentalErrorDescriptor ResolverErrorSolicitud(string codigo) => codigo switch
    {
        "SOL_CTX_INVALID_REQUEST" or "GD_DOCUMENT_CONTEXT_INVALID_REQUEST" or "GD_DOCUMENT_CONTEXT_SOURCE_INVALID" => new(codigo, "Revise las referencias y los límites del contexto solicitado.", 400),
        "SOL_CTX_UNAUTHORIZED" => new(codigo, "Debe autenticarse para consultar el contexto.", 401),
        "SOL_CTX_FORBIDDEN" or "GD_DOCUMENT_CONTEXT_FORBIDDEN" => new(codigo, "No se pudo acreditar acceso vigente al contexto solicitado.", 403),
        "SOL_CTX_NOT_FOUND" or "GD_DOCUMENT_CONTEXT_NOT_FOUND" => new(codigo, "No se encontró un contexto resoluble con las referencias indicadas.", 404),
        "SOL_CTX_AMBIGUOUS" or "SOL_CTX_REFERENCE_CONFLICT" or "GD_DOCUMENT_CONTEXT_AMBIGUOUS" or "GD_DOCUMENT_CONTEXT_WORKFLOW_MISMATCH" => new(codigo, "Las referencias no identifican un contexto único y coherente.", 409),
        "SOLICITUD_CONTEXTO_REVISION_CONFLICTO" or "SOLICITUD_INDEXACION_INVENTARIO_CAMBIO"
            or "STORAGE_PROCESSING_OBSERVATION_CONFLICT" or "STORAGE_PROCESSING_PREPARED_STALE" =>
            new("SOL_CTX_REFERENCE_CONFLICT", "El contexto cambió durante la lectura; vuelva a consultar.", 409),
        "GD_DOCUMENT_CONTEXT_CONFIGURATION_INVALID" => new(codigo, "No se pudo acreditar la configuración documental del contexto.", 500),
        "GD_LISTA_DOCUMENTOS_QUERY_ERROR" => new(codigo, "No se pudo consultar el listado documental.", 500),
        _ => new("SOL_CTX_READ_FAILED", "No se pudo completar la consulta del contexto documental.", 500)
    };
}

/// <summary>Reutiliza diagnóstico de listado y sanitización existentes; nunca publica excepciones ni SQL.</summary>
/// <param name="logger">Registro de eventos seguros correlacionados.</param>
public sealed class SolicitudDocumentalContextErrorResponseFactory(ILogger<SolicitudDocumentalContextErrorResponseFactory> logger)
{
    /// <summary>Proyecta un fallo conservando la causa como entrada privada y publica solo diagnóstico permitido.</summary>
    /// <param name="codigo">Código controlado del catálogo.</param>
    /// <param name="requestId">Correlación validada por servidor.</param>
    /// <param name="etapa">Etapa interna normalizada por el proyector compartido.</param>
    /// <param name="causa">Causa original opcional, excluida de la respuesta y del log.</param>
    /// <param name="usuarioId">Actor ya resuelto, cuando existe.</param>
    /// <param name="duracionMs">Duración observada.</param>
    /// <returns>Sobre de error seguro también en Production.</returns>
    public AppResponses<SolicitudDocumentalContextResponseDto> CrearErrorSolicitud(string codigo, string requestId,
        string etapa, Exception? causa = null, int usuarioId = 0, long duracionMs = 0)
    {
        var descriptor = SolicitudDocumentalErrorCatalog.ResolverErrorSolicitud(codigo);
        var respuesta = new ResultadoConsultaConCausa
        {
            Causa = causa,
            success = false, message = descriptor.Codigo,
            data = new() { AgentContext = new() { RequestId = requestId, ContextRequestId = Guid.NewGuid().ToString("D"), ContextStatus = "failed" } },
            meta = new() { RequestId = requestId, Status = descriptor.EstadoHttp < 500 ? "rejected" : "error" },
            errors = [new AppError { Type = descriptor.EstadoHttp < 500 ? "Validation" : "Technical",
                Code = descriptor.Codigo, UserMessage = descriptor.Mensaje, Message = descriptor.Mensaje }]
        };
        var codigoResultado = 0;
        for (var actual = causa; actual is not null; actual = actual.InnerException)
            if (actual.Data["CodigoResultadoListado"] is int observado && observado != 0) codigoResultado = observado;
        DiagnosticoListadoDocumental.CompletarFallo(respuesta, requestId, etapa, causa, codigoResultado);
        var metadata = respuesta.meta!.Metadata!;
        if (etapa == "prepared-read")
        {
            metadata["Stage"] = "prepared-read";
            metadata["Operation"] = "ConsultarContextoPreparadoSolicitud";
        }
        for (var actual = causa; actual is not null; actual = actual.InnerException)
        {
            if (actual is StorageProcessingException storage && storage.Code is "STORAGE_PROCESSING_SCOPE_MISSING" or "STORAGE_PROCESSING_SCOPE_INVALID"
                or "STORAGE_PROCESSING_ALIAS_UNKNOWN" or "STORAGE_PROCESSING_CABINET_UNRESOLVED")
            {
                metadata["TechnicalCode"] = storage.Code;
                metadata["TechnicalDetail"] = "No se pudo acreditar la identidad documental configurada en el servidor.";
                break;
            }
        }
        for (var actual = causa; actual is not null; actual = actual.InnerException)
        {
            if (metadata.GetValueOrDefault("TechnicalCode") is not null) break;
            if (actual is not StorageProcessingException preparado) continue;
            var detalleControlado = preparado.Code switch
            {
                "SOLICITUD_CONTEXTO_REVISION_CONFLICTO" => "La revisión del contexto preparado cambió durante la consulta.",
                "SOLICITUD_INDEXACION_INVENTARIO_CAMBIO" => "Cambió el inventario autorizado durante la consulta.",
                "STORAGE_PROCESSING_OBSERVATION_CONFLICT" => "Cambió el resultado común observado durante la consulta.",
                "STORAGE_PROCESSING_PREPARED_STALE" => "La versión preparada ya no es vigente.",
                "STORAGE_PROCESSING_PREPARED_ARTIFACT_MISSING" => "No está disponible el artefacto común requerido.",
                "STORAGE_PROCESSING_PREPARED_REFERENCE_INVALID" => "No se pudo acreditar la pertenencia de una referencia preparada.",
                "STORAGE_PROCESSING_PREPARED_READ_FAILED" => "Falló la consulta del resultado común preparado.",
                "MYSQL_QUERY_TIMEOUT" => "Se agotó el tiempo de espera de la consulta.",
                "MYSQL_1054" => "No está disponible una columna requerida por la consulta.",
                "MYSQL_1146" => "No está disponible una tabla requerida por la consulta.",
                _ => null
            };
            if (detalleControlado is not null)
            {
                metadata["TechnicalCode"] = preparado.Code;
                metadata["TechnicalDetail"] = detalleControlado;
            }
        }
        if (metadata.GetValueOrDefault("TechnicalDetail") is string detalle)
            metadata["TechnicalDetail"] = StorageErrorResponseFactory.Sanitize(detalle);
        for (var actual = causa; actual is not null; actual = actual.InnerException)
            if (actual is DatabaseOperationDiagnosticException diagnostico && diagnostico.Diagnostic.Secondary.Count > 0)
            {
                metadata["SecondaryFailureCount"] = diagnostico.Diagnostic.Secondary.Count;
                break;
            }
        DiagnosticoListadoDocumental.RegistrarFallo(logger, respuesta, usuarioId, duracionMs, descriptor.Codigo);
        return respuesta;
    }

    /// <summary>Obtiene el HTTP del catálogo a partir del primer error, sin confiar en estado enviado por cliente.</summary>
    /// <param name="respuesta">Sobre producido por el caso de uso o la frontera.</param>
    /// <returns>200 para éxito o estado cerrado del descriptor de error.</returns>
    public static int ObtenerEstadoHttpSolicitud(AppResponses<SolicitudDocumentalContextResponseDto> respuesta) => respuesta.success
        ? 200 : SolicitudDocumentalErrorCatalog.ResolverErrorSolicitud(respuesta.errors?.OfType<AppError>().FirstOrDefault()?.Code ?? "").EstadoHttp;
}
