using System.Data.Common;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.GestorDocumental.Documentos.ListaDocumentosRadicados;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;

namespace MiApp.Services.Service.GestorDocumental.Documentos.ListaDocumentosRadicados;

/// <summary>Proyecta únicamente diagnósticos controlados; los mensajes del proveedor nunca llegan a respuesta o logs.</summary>
public static class DiagnosticoListadoDocumental
{
    /// <summary>Enlaza el fallo de repositorio con su respuesta pública sin serializar la causa interna.</summary>
    /// <typeparam name="T">Tipo del contenido público de la respuesta.</typeparam>
    /// <param name="respuesta">Respuesta cuyo mensaje, código y estado HTTP se conservan.</param>
    /// <param name="origen">Resultado fallido del repositorio; puede conservar una causa interna no serializable.</param>
    /// <param name="requestId">Correlación de la petición en curso.</param>
    public static void PropagarFalloRepositorio<T>(AppResponses<T> respuesta,
        AppResponses<MiApp.DTOs.DTOs.GestorDocumental.Documentos.ListaDocumentosRadicados.ListaDocumentosRadicadosQueryResultDto> origen,
        string requestId)
    {
        var interno = origen as ResultadoLecturaListadoDocumental;
        var etapa = interno?.DiagnosticoInterno.Operation ?? (origen.meta?.Status == "validation" ? "validate" : "read-rows");
        CompletarFallo(respuesta, requestId, etapa, interno?.DiagnosticoInterno.Cause, interno?.CodigoResultado ?? 0);
    }

    /// <summary>Añade etapa, operación y causa numérica conocida usando listas controladas antes de cualquier límite de tamaño.</summary>
    /// <typeparam name="T">Tipo del contenido público que permanece sin cambios.</typeparam>
    /// <param name="respuesta">Envoltorio compatible al que se agrega diagnóstico seguro.</param>
    /// <param name="requestId">Correlación acreditada de la petición.</param>
    /// <param name="etapa">Etapa interna; los valores ajenos a la lista controlada se normalizan.</param>
    /// <param name="causa">Causa disponible en memoria; no se convierte a texto ni se registra.</param>
    /// <param name="codigoResultado">Código numérico observado en un resultado fallido sin excepción.</param>
    public static void CompletarFallo<T>(AppResponses<T> respuesta, string requestId, string etapa,
        Exception? causa = null, int codigoResultado = 0)
    {
        var etapaSegura = etapa is "validate" or "context" or "read-rows" or "read-total" or "boundary" or "action"
            ? etapa : "query";
        var operacion = etapaSegura switch
        {
            "validate" => "ValidarConsultaDocumental",
            "context" => "ResolverContextoDocumental",
            "read-rows" => "ConsultarFilasDocumentales",
            "read-total" => "ConsultarTotalDocumentos",
            "boundary" => "AtenderConsultaDocumentalHttp",
            "action" => "AtenderAccionDocumental",
            _ => "ConsultarListadoDocumental"
        };
        var (codigo, detalle) = ClasificarCausaDisponible(causa, codigoResultado);
        respuesta.meta ??= new AppMeta { Status = "error" };
        respuesta.meta.RequestId = string.IsNullOrWhiteSpace(requestId) ? "unavailable" : requestId.Trim();
        respuesta.meta.Metadata = new Dictionary<string, object?>
        {
            ["Stage"] = etapaSegura, ["Operation"] = operacion,
            ["TechnicalCode"] = codigo, ["TechnicalDetail"] = detalle
        };
    }

    /// <summary>Registra el diagnóstico ya proyectado, sin adjuntar excepciones ni identificadores documentales.</summary>
    /// <typeparam name="T">Contenido del envoltorio cuyo diagnóstico se observa.</typeparam>
    /// <param name="logger">Logger del servicio que recibió el fallo.</param>
    /// <param name="respuesta">Respuesta que ya contiene proyección controlada y correlación.</param>
    /// <param name="usuarioId">Actor autenticado cuando pudo resolverse.</param>
    /// <param name="duracionMs">Tiempo observado de la operación en milisegundos.</param>
    /// <param name="codigoPublico">Código estable del catálogo de esta frontera.</param>
    public static void RegistrarFallo<T>(ILogger logger, AppResponses<T> respuesta,
        int usuarioId, long duracionMs, string codigoPublico)
    {
        var metadata = respuesta.meta?.Metadata;
        logger.LogError(
            "Listado documental fallido requestId={RequestId} usuarioId={UsuarioId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} technicalCode={TechnicalCode}",
            respuesta.meta?.RequestId, usuarioId > 0 ? usuarioId : (int?)null, metadata?.GetValueOrDefault("Stage"),
            metadata?.GetValueOrDefault("Operation"), codigoPublico, respuesta.meta?.Status,
            duracionMs, metadata?.GetValueOrDefault("TechnicalCode"));
    }

    /// <summary>Clasifica la cadena principal por tipo y número; las descripciones arbitrarias no participan en la proyección.</summary>
    /// <param name="causa">Excepción original, opcional, con su cadena interna conservada.</param>
    /// <param name="codigoResultado">Código observado cuando el motor solo devolvió un resultado fallido.</param>
    /// <returns>Código y detalle controlados; ambos null cuando no se acredita una causa técnica.</returns>
    private static (string? Codigo, string? Detalle) ClasificarCausaDisponible(Exception? causa, int codigoResultado)
    {
        for (var profundidad = 0; causa is not null && profundidad < 16; profundidad++, causa = causa.InnerException)
        {
            if (causa is DatabaseOperationDiagnosticException diagnostico &&
                diagnostico.Data["CodigoResultadoListado"] is int observado && observado != 0)
                codigoResultado = observado;
            if (causa is MySqlException mysql)
                return ($"MYSQL_{mysql.Number}", mysql.Number switch
                {
                    1045 => "El proveedor rechazó la autenticación requerida para consultar.",
                    1054 => "No está disponible una columna requerida por la consulta.",
                    1064 => "El proveedor rechazó la sintaxis de la consulta.",
                    1146 => "No está disponible una tabla requerida por la consulta.",
                    1205 => "Se agotó el tiempo de espera de un bloqueo de lectura.",
                    _ => null
                });
            if (causa is TimeoutException) return ("TIMEOUT", "Se agotó el tiempo de espera de la consulta.");
            if (causa is DbException proveedor) return ($"DB_{proveedor.ErrorCode}", null);
        }
        return codigoResultado != 0 ? ($"RESULTADO_{codigoResultado}", null) : (null, null);
    }
}
