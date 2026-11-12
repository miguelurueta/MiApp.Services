using System.Diagnostics;
using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;

namespace MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;

/// <summary>Proyecta únicamente el diagnóstico controlado de la selección, conservando el contrato funcional del consumidor.</summary>
public static class ErroresSeleccionPlantilla
{
    /// <summary>Conserva el resultado y causa interna del selector, incluso si una implementación lanza o devuelve null.</summary>
    /// <param name="repositorio">Selector compartido al que se delega la lectura.</param>
    /// <param name="alias">Alias autenticado de la operación.</param>
    /// <param name="direccion">Dirección explícita aportada por el consumidor.</param>
    /// <param name="diagnostico">Captura interna opcional de la causa disponible.</param>
    /// <returns>Resultado del selector o fallo interno controlado, sin lanzar un error técnico crudo hacia la frontera.</returns>
    public static async Task<AppResponses<SystemPlantillaRadicado>> ConsultarPlantillaConDiagnosticoAsync(
        ISystemPlantillaRadicadoR repositorio, string alias, DireccionPlantillaRadicacion direccion,
        DatabaseOperationDiagnostics? diagnostico = null)
    {
        var captura = diagnostico ?? new DatabaseOperationDiagnostics();
        try
        {
            var resultado = await repositorio.ConsultarPlantillaPredeterminadaPorDireccionAsync(alias, direccion, captura);
            if (resultado is not null) return resultado;
            captura.Capture("read-da-template", null);
        }
        catch (Exception causa)
        {
            captura.Capture("read-da-template", causa);
        }
        var codigo = captura.Cause is TimeoutException
            ? "PLANTILLA_CONSULTA_TIMEOUT" : "PLANTILLA_CONSULTA_SIN_CAUSA_TECNICA";
        return new AppResponses<SystemPlantillaRadicado>
        {
            success = false, data = null!,
            meta = new AppMeta { Status = "ERROR", Metadata = new Dictionary<string, object?>
                { ["TechnicalCode"] = codigo, ["Stage"] = "lookup", ["Operation"] = "read-da-template",
                    ["SelectorThrew"] = captura.Cause is not null } }
        };
    }

    private static readonly IReadOnlyDictionary<string, string> DetallesControlados = new Dictionary<string, string>
    {
        ["PLANTILLA_DIRECCION_INVALIDA"] = "La dirección documental no está reconocida.",
        ["PLANTILLA_CONTEXTO_INVALIDO"] = "No se pudo resolver el contexto autenticado.",
        ["PLANTILLA_TRANSACCION_INVALIDA"] = "La revalidación requiere la conexión y transacción activas del llamador.",
        ["PLANTILLA_SIN_ACTIVA"] = "No existe una plantilla activa para la dirección solicitada.",
        ["PLANTILLA_ACTIVAS_MULTIPLES"] = "Existe más de una plantilla activa para la dirección solicitada.",
        ["PLANTILLA_SELECCION_INCOMPATIBLE"] = "La configuración no corresponde a la dirección y estado solicitados.",
        ["PLANTILLA_MARCA_INCOHERENTE"] = "La única plantilla activa no está marcada como predeterminada.",
        ["PLANTILLA_METADATA_INVALIDA"] = "La identidad o tabla configurada para la plantilla es inválida.",
        ["PLANTILLA_SELECCION_CAMBIO"] = "La selección operativa cambió desde la prevalidación.",
        ["PLANTILLA_METADATA_CAMBIO"] = "La configuración de la plantilla cambió desde la prevalidación.",
        ["PLANTILLA_TRAMITE_INCOMPATIBLE"] = "El trámite no pertenece a la plantilla operativa validada.",
        ["PLANTILLA_CONSULTA_TIMEOUT"] = "Se agotó el tiempo de consulta de la configuración de plantillas.",
        ["TRAMITE_CONTEXTO_INVALIDO"] = "No fue posible validar el contexto del trámite.",
        ["TRAMITE_CONSULTA_TIMEOUT"] = "Se agotó el tiempo de consulta de los días del trámite.",
        ["TRAMITE_CONSULTA_SIN_CAUSA_TECNICA"] = "No fue posible consultar los días del trámite; no hay una causa técnica disponible.",
        ["PLANTILLA_CONSULTA_SIN_CAUSA_TECNICA"] = "No fue posible consultar la configuración; no hay una causa técnica disponible."
    };

    /// <summary>Devuelve fallo correlacionado con código/mensaje funcional del endpoint y metadata técnica controlada separada.</summary>
    /// <typeparam name="T">Tipo de datos público que conserva el consumidor.</typeparam>
    /// <param name="origen">Resultado interno del selector; no se publican sus mensajes ni objetos arbitrarios.</param>
    /// <param name="requestId">Correlación vigente; la frontera HTTP completará la del contexto real cuando falte.</param>
    /// <param name="codigoPublico">Código estable del consumidor, proporcionado por su catálogo o constante.</param>
    /// <param name="mensajePublico">Mensaje funcional controlado del consumidor, sin diagnóstico concatenado.</param>
    /// <param name="estadoMeta">Estado compatible del consumidor; ERROR cuando no se especifica otro.</param>
    /// <param name="campo">Campo público compatible del rechazo, si el consumidor ya lo declara.</param>
    /// <param name="mensajeUsuario">Mensaje funcional compatible del error cuando difiere del mensaje principal.</param>
    /// <param name="tipoError">Clasificación pública compatible del consumidor.</param>
    /// <returns>Respuesta fallida sin datos, con código estable y proyección sanitizada antes de cualquier límite.</returns>
    public static AppResponses<T> PropagarFalloSeleccionPlantilla<T>(
        AppResponses<SystemPlantillaRadicado>? origen, string? requestId,
        string codigoPublico = "PLANTILLA_RADICACION_DEFAULT_NOT_FOUND",
        string mensajePublico = "No fue posible validar la plantilla de radicación.",
        string estadoMeta = "ERROR", string? campo = null, string? mensajeUsuario = null, string tipoError = "Error")
    {
        var codigoOrigen = origen?.meta?.Metadata?.GetValueOrDefault("TechnicalCode") as string;
        var codigoSeguro = "PLANTILLA_CONSULTA_SIN_CAUSA_TECNICA";
        var detalleSeguro = DetallesControlados[codigoSeguro];
        if (codigoOrigen is not null && DetallesControlados.TryGetValue(codigoOrigen, out var detalleConocido))
        {
            codigoSeguro = codigoOrigen;
            detalleSeguro = detalleConocido;
        }
        else if (codigoOrigen is not null && Regex.IsMatch(codigoOrigen, "^(MYSQL|DB|RESULTADO)_-?[0-9]{1,10}$", RegexOptions.CultureInvariant))
        {
            codigoSeguro = codigoOrigen;
            detalleSeguro = "El proveedor informó un fallo al consultar la configuración de plantillas.";
        }
        var operacionOrigen = origen?.meta?.Metadata?.GetValueOrDefault("Operation") as string;
        var operacion = operacionOrigen is "revalidate-da-template" or "validate-da-procedure-template" or "read-da-procedure"
            ? operacionOrigen : "read-da-template";
        var candidato = requestId ?? Activity.Current?.TraceId.ToString();
        var correlacion = candidato is not null && Regex.IsMatch(candidato, "^[A-Za-z0-9._-]{1,128}$", RegexOptions.CultureInvariant)
            ? candidato : Guid.NewGuid().ToString("N");
        return new AppResponses<T>
        {
            success = false, message = mensajePublico, data = default!,
            errors = [new AppError { Code = codigoPublico, Field = campo ?? codigoPublico, Type = tipoError,
                Message = mensajePublico, UserMessage = mensajeUsuario ?? mensajePublico }],
            meta = new AppMeta
            {
                Status = estadoMeta, RequestId = correlacion,
                Metadata = new Dictionary<string, object?>
                {
                    ["Stage"] = operacion.StartsWith("read-", StringComparison.Ordinal) ? "lookup" : "validation",
                    ["Operation"] = operacion,
                    ["TechnicalCode"] = codigoSeguro, ["TechnicalDetail"] = detalleSeguro
                }
            }
        };
    }

    /// <summary>Rechaza un trámite que contradice la plantilla operativa sin exponer identidades documentales.</summary>
    /// <typeparam name="T">Tipo de datos público del consumidor.</typeparam>
    /// <param name="requestId">Correlación disponible en el contexto actual.</param>
    /// <param name="campo">Campo real del contrato público que identifica el trámite.</param>
    /// <returns>Fallo de pertenencia con etapa de validación y código estable de este rechazo nuevo.</returns>
    public static AppResponses<T> RechazarTramiteDeOtraPlantilla<T>(string? requestId, string campo = "idTipoTramite")
        => PropagarFalloSeleccionPlantilla<T>(new AppResponses<SystemPlantillaRadicado>
        {
            success = false,
            meta = new AppMeta { Metadata = new Dictionary<string, object?>
                { ["TechnicalCode"] = "PLANTILLA_TRAMITE_INCOMPATIBLE", ["Operation"] = "validate-da-procedure-template" } }
        }, requestId, "PLANTILLA_RADICACION_TRAMITE_INCOMPATIBLE",
            "El trámite no pertenece a la plantilla de radicación de esta operación.", campo: campo, tipoError: "Validation");

    /// <summary>Adjunta fallos secundarios controlados sin reemplazar el diagnóstico primario ni publicar excepciones.</summary>
    /// <typeparam name="T">Tipo de datos de la respuesta primaria.</typeparam>
    /// <param name="respuesta">Respuesta primaria que se conserva.</param>
    /// <param name="diagnostico">Cadena interna con secundarias de rollback o limpieza.</param>
    /// <returns>La misma respuesta con una descripción segura de las secundarias disponibles.</returns>
    public static AppResponses<T> ConservarFallosSecundariosSeleccion<T>(AppResponses<T> respuesta, DatabaseOperationDiagnostics diagnostico)
    {
        if (diagnostico.Secondary.Count == 0) return respuesta;
        respuesta.meta ??= new AppMeta { Status = "ERROR" };
        respuesta.meta.Metadata ??= new Dictionary<string, object?>();
        respuesta.meta.Metadata["SecondaryErrors"] = diagnostico.Secondary.Select(secundaria =>
        {
            var operacion = secundaria.Operation switch
            {
                "rollback-radicacion" => "rollback-radicacion",
                "dispose-transaction-radicacion" => "dispose-transaction-radicacion",
                "dispose-connection-radicacion" => "dispose-connection-radicacion",
                _ => "secondary-template-operation"
            };
            return new Dictionary<string, object?>
            {
                ["Operation"] = operacion, ["TechnicalCode"] = "PLANTILLA_FALLO_SECUNDARIO",
                ["TechnicalDetail"] = "Falló una operación secundaria de rollback o limpieza; se conserva el rechazo principal."
            };
        }).ToArray();
        return respuesta;
    }
}
