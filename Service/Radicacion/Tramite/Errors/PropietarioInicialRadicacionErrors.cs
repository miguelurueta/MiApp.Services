using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Tramite;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Services.Service.Workflow.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Tramite.Errors;

/// <summary>Catálogo y proyección controlada para los fallos de preparación del propietario inicial, sin migrar otros errores de Radicación.</summary>
public static class PropietarioInicialRadicacionErrors
{
    private static readonly IReadOnlyDictionary<string, string> Motivos = new Dictionary<string, string>
    {
        ["ACTOR_SIN_RELACION"] = "El actor de Gestión no tiene una relación Workflow configurada.",
        ["ALIAS_REQUERIDO"] = "No está disponible el alias Workflow del contexto autenticado.",
        ["DEPENDENCIA_NO_CONFIGURADA"] = "No está disponible una dependencia para preparar al propietario inicial.",
        ["IDENTIDAD_AUSENTE"] = "No existe una identidad Workflow utilizable para el actor de Gestión.",
        ["IDENTIDAD_AMBIGUA"] = "Hay más de una identidad Workflow relacionada con el actor de Gestión.",
        ["RELACION_CRUZADA"] = "Las relaciones de Gestión, cuenta, grupo o ruta del actor no son coherentes.",
        ["CUENTA_NO_HABILITADA"] = "La cuenta Workflow del actor está bloqueada o su acceso ha vencido.",
        ["GRUPO_ACTIVIDAD_INVALIDOS"] = "No existe un grupo habilitado con actividad válida en la ruta habilitada del trámite.",
        ["RUTA_INCOMPATIBLE"] = "La ruta del actor no coincide con la ruta canónica del trámite.",
        ["PROPIETARIO_FLUJO_INCOMPATIBLE"] = "La configuración inicial de flujo prescribe un propietario efectivo diferente del actor.",
        ["CONSULTA_FALLIDA"] = "Una dependencia no pudo completar la preparación; no se dispone de una causa más precisa."
    };

    /// <summary>Crea un error funcional y diagnóstico técnico seguros usando únicamente motivos controlados y la proyección de causa existente.</summary>
    /// <param name="motivo">Clave de catálogo del fallo observado; las claves desconocidas se reducen a fallo no clasificado.</param>
    /// <param name="operacion">Etapa interna permitida de resolución de identidad, cuenta o grupo del actor.</param>
    /// <param name="requestId">Correlación de la solicitud HTTP que debe conservarse en la respuesta y el log.</param>
    /// <param name="causa">Excepción interna opcional cuya cadena tipada se clasifica sin utilizar sus mensajes.</param>
    /// <returns>AppResponses fallido con código funcional estable, detalle técnico permitido y datos nulos.</returns>
    public static AppResponses<RegistrarRadicacionEntranteResponseDto> CrearRespuestaFalloPropietarioInicial(
        string motivo, string operacion, string requestId, Exception? causa = null)
    {
        if (!Motivos.ContainsKey(motivo)) motivo = "CONSULTA_FALLIDA";
        if (operacion is not ("resolver-identidad-actor" or "consultar-cuenta-actor" or "validar-grupo-actividad-ruta"))
            operacion = "resolver-identidad-actor";
        var codigo = "RADICACION_PROPIETARIO_INICIAL_" + motivo;
        const string mensajeUsuario = "No fue posible preparar al propietario inicial de la tarea Workflow. Revise la configuración del actor y del trámite.";
        var metadata = causa == null
            ? new Dictionary<string, object?> { ["TechnicalCode"] = codigo, ["TechnicalDetail"] = Motivos[motivo] }
            : WorkflowTerminationDiagnostics.ToMetadata(WorkflowTerminationDiagnostics.FromException(causa, operacion == "validar-grupo-actividad-ruta" ? WorkflowFailureOperation.ReadActivity : WorkflowFailureOperation.ReadIdentity));
        metadata["Stage"] = motivo == "CONSULTA_FALLIDA" ? "lookup" : "validation";
        metadata["Operation"] = operacion;
        return new AppResponses<RegistrarRadicacionEntranteResponseDto>
        {
            success = false,
            message = mensajeUsuario,
            data = null!,
            errors = [new AppError { Code = codigo, UserMessage = mensajeUsuario, Message = mensajeUsuario, Type = "Workflow", Field = "PropietarioInicialWorkflow" }],
            meta = new AppMeta { Status = "ERROR", RequestId = requestId, ResponseVersion = "1.0", Metadata = metadata }
        };
    }
}
