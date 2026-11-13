using System.Data.Common;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Repository.Repositorio.DataAccess;

namespace MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;

/// <summary>Proyecta motivos internos mediante textos controlados; nunca convierte excepciones a mensajes públicos.</summary>
public static class ErroresResolucionDocumental
{
    /// <summary>Obtiene una correlación segura preservando identificadores HTTP válidos, incluidos sus dos puntos.</summary>
    /// <param name="requestId">Correlación aportada por el contexto backend.</param>
    /// <returns>Identificador válido o una correlación nueva cuando el valor no es seguro.</returns>
    public static string NormalizarCorrelacionDocumental(string? requestId)
        => requestId is not null && Regex.IsMatch(requestId, "^[A-Za-z0-9:._-]{1,128}$", RegexOptions.CultureInvariant)
            ? requestId : Guid.NewGuid().ToString("N");

    /// <summary>Construye un fallo nuevo interno con motivo, mensaje funcional y diagnóstico separados.</summary>
    /// <typeparam name="T">Dato interno esperado por el consumidor.</typeparam>
    /// <param name="motivo">Motivo controlado de la resolución.</param>
    /// <param name="requestId">Correlación backend normalizada antes de registrarla.</param>
    /// <param name="operacion">Operación interna reconocida; se descarta texto arbitrario.</param>
    /// <param name="diagnostico">Causa disponible y secundarios; no se adjunta ni serializa.</param>
    /// <returns>Respuesta fallida segura; el adaptador del consumidor conserva su contrato público al adoptarla.</returns>
    public static AppResponses<T?> CrearFalloResolucionDocumental<T>(MotivoResolucionDocumental motivo,
        string? requestId, string operacion, DatabaseOperationDiagnostics diagnostico) where T : class
    {
        var (codigo, mensaje, estado) = motivo switch
        {
            MotivoResolucionDocumental.EntradaInvalida => ("DOCUMENTAL_ENTRADA_INVALIDA", "Verifica la identidad del documento solicitado.", 400),
            MotivoResolucionDocumental.ContextoInvalido => ("DOCUMENTAL_CONTEXTO_INVALIDO", "No fue posible validar el contexto de consulta.", 400),
            MotivoResolucionDocumental.PlantillaNoEncontrada => ("DOCUMENTAL_PLANTILLA_NO_ENCONTRADA", "No se encontró la plantilla solicitada.", 404),
            MotivoResolucionDocumental.TablaNoPermitida => ("DOCUMENTAL_TABLA_NO_PERMITIDA", "La configuración documental no es válida.", 409),
            MotivoResolucionDocumental.EsquemaIncompatible => ("DOCUMENTAL_ESQUEMA_INCOMPATIBLE", "La configuración documental no es compatible.", 409),
            MotivoResolucionDocumental.ReferenciaNoEncontrada => ("DOCUMENTAL_REFERENCIA_NO_ENCONTRADA", "No se encontró el documento solicitado.", 404),
            MotivoResolucionDocumental.ReferenciaAmbigua => ("DOCUMENTAL_REFERENCIA_AMBIGUA", "No fue posible identificar un único documento.", 409),
            MotivoResolucionDocumental.ReferenciaHuerfana => ("DOCUMENTAL_REFERENCIA_HUERFANA", "No se pudo confirmar la referencia documental.", 409),
            MotivoResolucionDocumental.IdentidadInconsistente => ("DOCUMENTAL_IDENTIDAD_INCONSISTENTE", "La identidad documental no coincide con su configuración.", 409),
            _ => ("DOCUMENTAL_CONSULTA_FALLIDA", "No fue posible consultar la identidad documental.", 500)
        };
        var tecnica = estado == 500;
        var codigoTecnico = tecnica ? ObtenerCodigoTecnicoDocumental(diagnostico.Cause) : codigo;
        var detalle = tecnica
            ? codigoTecnico == "DOCUMENTAL_CAUSA_NO_DISPONIBLE"
                ? "La consulta falló sin una causa técnica disponible."
                : "La dependencia informó un fallo al consultar la identidad documental."
            : motivo switch
            {
                MotivoResolucionDocumental.EntradaInvalida => "Los identificadores deben ser positivos y el consecutivo debe estar completo y dentro de la longitud permitida.",
                MotivoResolucionDocumental.ContextoInvalido => "No se acreditó el alias, el actor o la correspondencia de los recursos de la operación.",
                MotivoResolucionDocumental.PlantillaNoEncontrada => "No existe configuración para la plantilla explícita solicitada.",
                MotivoResolucionDocumental.TablaNoPermitida => "El identificador configurado no cumple la sintaxis permitida para una tabla documental.",
                MotivoResolucionDocumental.EsquemaIncompatible => "El proveedor, las columnas requeridas o la dirección persistida no corresponden al esquema reconocido.",
                MotivoResolucionDocumental.ReferenciaNoEncontrada => "El índice general no contiene una referencia para el consecutivo completo solicitado.",
                MotivoResolucionDocumental.ReferenciaAmbigua => "Se hallaron varias coincidencias donde se exige una identidad documental única.",
                MotivoResolucionDocumental.ReferenciaHuerfana => "Una referencia del índice general no puede confirmarse con su configuración y fila documental.",
                _ => "No coinciden los componentes de identidad entre la referencia, la configuración y el documento."
            };
        var operacionSegura = operacion is "resolve-document-table" or "resolve-document-identity" or "resolve-operation-template"
            ? operacion : "resolve-document-identity";
        return new()
        {
            success = false, message = mensaje, data = null,
            errors = [new AppError { Code = codigo, UserMessage = mensaje, Message = mensaje,
                Field = "documento", Type = tecnica ? "Technical" : "Business" }],
            meta = new AppMeta { Status = tecnica ? "ERROR" : "REJECTED", RequestId = NormalizarCorrelacionDocumental(requestId),
                ResponseVersion = "1.0", Metadata = new Dictionary<string, object?> {
                    ["Stage"] = tecnica ? "lookup" : "validation", ["Operation"] = operacionSegura,
                    ["TechnicalCode"] = codigoTecnico, ["TechnicalDetail"] = detalle, ["SuggestedHttpStatus"] = estado } }
        };
    }

    /// <summary>Lee únicamente tipo/código numérico de la cadena disponible, sin examinar ni publicar mensajes.</summary>
    /// <param name="causa">Causa principal interna, nunca convertida a texto.</param>
    /// <returns>Código controlado de timeout/proveedor/causa desconocida.</returns>
    private static string ObtenerCodigoTecnicoDocumental(Exception? causa)
    {
        var conocida = causa is not null;
        for (var profundidad = 0; causa is not null && profundidad < 8; profundidad++, causa = causa.InnerException)
        {
            if (causa is TimeoutException) return "DOCUMENTAL_CONSULTA_TIMEOUT";
            if (causa is DbException proveedor) return "DB_" + proveedor.ErrorCode;
        }
        return conocida ? "DOCUMENTAL_CAUSA_NO_CLASIFICADA" : "DOCUMENTAL_CAUSA_NO_DISPONIBLE";
    }
}
