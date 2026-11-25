using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MySql.Data.MySqlClient;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Conserva HTTP y envoltorio de la operación nueva sin alterar la factoría ni el GET anteriores.</summary>
/// <param name="EstadoHttp">Estado definido por el catálogo de actualización.</param>
/// <param name="Respuesta">Respuesta pública sin causa cruda ni datos documentales.</param>
public sealed record ErrorHttpActualizacionTipologia(int EstadoHttp,
    AppResponses<ActualizarTipologiaDocumentalResponseDto> Respuesta);

/// <summary>Construye diagnóstico público controlado y registra el mismo identificador de correlación.</summary>
public interface IErrorActualizacionTipologiaFactory
{
    /// <summary>Publica el código funcional y contexto técnico seguro sin serializar la excepción.</summary>
    /// <param name="codigo">Código funcional decidido después de acreditar el estado de efectos/recuperación.</param>
    /// <param name="requestId">Correlación generada por el servidor, compartida con el recorrido de la petición.</param>
    /// <param name="etapa">Etapa controlada del servidor; puede sustituirse por la causa tipada disponible.</param>
    /// <param name="operacion">Operación controlada del servidor que informa el fallo.</param>
    /// <param name="duracionMs">Duración medida por el servidor, sin incluir datos del documento.</param>
    /// <param name="usuarioId">Identidad acreditada cuando se ha podido resolver.</param>
    /// <param name="causa">Cadena original conservada en memoria; su texto crudo nunca se publica ni se registra.</param>
    /// <param name="campo">Propiedad de contrato conocida, solo para errores de validación.</param>
    /// <returns>Estado HTTP y AppResponses con código, mensaje funcional, correlación y diagnóstico seguro.</returns>
    ErrorHttpActualizacionTipologia CrearRespuestaError(string codigo, string? requestId, string etapa,
        string operacion, long duracionMs, int? usuarioId = null, Exception? causa = null, string? campo = null);
}

/// <summary>Proyecta causas a códigos/descripciones controladas antes de limitar su longitud, también en Production.</summary>
public sealed class ErrorActualizacionTipologiaFactory : IErrorActualizacionTipologiaFactory
{
    private readonly ILogger<ErrorActualizacionTipologiaFactory> _logger;
    private const string Inesperado = "TIPDOC-UPD-UNEXPECTED";
    private static readonly IReadOnlyDictionary<string, TipologiasDocumentalesErrorDescriptor> Catalogo = new[]
    {
        CrearDescriptor("TIPDOC-UPD-REQUEST-INVALID", 400, "La solicitud de actualización no es válida.", "El cuerpo o los parámetros no cumplen el contrato de actualización."),
        CrearDescriptor("TIPDOC-UPD-AUTH-REQUIRED", 401, "Debe autenticarse para actualizar la tipología.", "No se acreditó una sesión autenticada para esta operación."),
        CrearDescriptor("TIPDOC-UPD-ACCESS-DENIED", 403, "No tiene autorización para actualizar este documento.", "No se acreditó el permiso de módulo o el acceso al recurso."),
        CrearDescriptor("TIPDOC-UPD-CONTEXT-NOT-FOUND", 404, "No se encontró el contexto documental.", "No se encontró el contexto después de los controles de exposición."),
        CrearDescriptor("TIPDOC-UPD-DOCUMENT-NOT-FOUND", 404, "No se encontró el documento.", "No se encontró el registro dentro del contexto acreditado."),
        CrearDescriptor("TIPDOC-UPD-RESPONSE-TYPE-NOT-ACCEPTABLE", 406, "No se puede responder con el formato solicitado.", "La negociación no admite una respuesta JSON de esta operación."),
        CrearDescriptor("TIPDOC-UPD-CONTEXT-MISMATCH", 409, "Las referencias no corresponden al contexto del documento.", "Una referencia contradice la identidad canónica acreditada."),
        CrearDescriptor("TIPDOC-UPD-INVENTORY-INVALID", 409, "El documento no tiene un registro de inventario válido.", "La identidad o cardinalidad del inventario requerido no es válida."),
        CrearDescriptor("TIPDOC-UPD-TYPOLOGY-NOT-APPLICABLE", 409, "La tipología no está disponible para este trámite.", "No se acreditó una regla del trámite y dirección para la selección."),
        CrearDescriptor("TIPDOC-UPD-CONTEXT-AMBIGUOUS", 409, "No se pudo determinar un destino documental único.", "La lectura necesaria no produjo una identidad única."),
        CrearDescriptor("TIPDOC-UPD-TYPOLOGY-REQUIRED", 409, "La configuración exige una tipología documental.", "La política vigente acreditada no permite retirar la tipología."),
        CrearDescriptor("TIPDOC-UPD-TYPOLOGY-NOT-UNIQUE", 409, "La tipología ya está asignada a otro documento del contexto.", "La restricción UNICO encontró otra asignación incompatible."),
        CrearDescriptor("TIPDOC-UPD-DOCUMENT-SIGNED", 409, "El documento firmado no admite el cambio de tipología.", "Las fuentes verificadas indican una firma del archivo actual."),
        CrearDescriptor("TIPDOC-UPD-EXPEDIENTE-UNAVAILABLE", 409, "El expediente relacionado no admite modificaciones.", "Un expediente asociado no tiene el estado disponible requerido."),
        CrearDescriptor("TIPDOC-UPD-RELATION-INCONSISTENT", 409, "Las relaciones documentales requieren revisión.", "Una referencia o representación requerida no es coherente."),
        CrearDescriptor("TIPDOC-UPD-CONCURRENT-CHANGE", 409, "El documento cambió durante la operación. Actualice su información antes de continuar.", "La revalidación detectó un cambio concurrente."),
        CrearDescriptor("TIPDOC-UPD-CONTENT-TYPE-NOT-SUPPORTED", 415, "Envíe la solicitud como application/json.", "El tipo de contenido no está admitido por esta operación."),
        CrearDescriptor("TIPDOC-UPD-CONFIGURATION-INVALID", 500, "No fue posible comprobar la configuración documental.", "La configuración necesaria falta, es ambigua o tiene un valor no reconocido."),
        CrearDescriptor("TIPDOC-UPD-RESTRICTION-CHECK-FAILED", 500, "No fue posible comprobar las restricciones del documento.", "La lectura o comprobación indicada no pudo completarse de forma fiable."),
        CrearDescriptor("TIPDOC-UPD-PERSISTENCE-FAILED", 500, "No fue posible completar la actualización de tipología.", "La operación falló y el coordinador acreditó su reversión o recuperación."),
        CrearDescriptor("TIPDOC-UPD-RECOVERY-PENDING", 500, "La operación requiere verificación antes de volver a intentarla.", "El resultado transaccional o la consistencia aún requieren reconciliación."),
        CrearDescriptor(Inesperado, 500, "No fue posible completar la operación.", "La operación no pudo completarse y no se dispone de una causa pública más específica.")
    }.ToDictionary(x => x.Code, StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Etapas = new(StringComparer.Ordinal)
    { "binding", "auth", "context", "lookup", "restrictions", "planning", "persistence", "xml", "recovery", "endpoint" };
    private static readonly HashSet<string> Operaciones = new(StringComparer.Ordinal)
    {
        "ResolverDocumentoInventario", "ResolverReglaTipologia", "ConsultarExigenciaTipologia", "ComprobarDocumentoSinFirmas",
        "ResolverExpedientesDisponibles", "ComprobarUnicidadTipologia", "PrepararAsignacionWorkflowRadicacion",
        "PrepararRetiradaTipologia", "PrepararCambioSoloTipologia", "ValidarEstadoDocumento", "ActualizarTipologiaWorkflowRadicacion",
        "LeerSolicitudActualizacionTipologia", "AutorizarActualizacionTipologia", "AplicarCambiosTipologia",
        "RegistrarAuditoriaTipologia", "RecuperarActualizacionTipologia", "ConsultarEvidenciaAuditoriaTipologia", "PrepararRecuperacionTipologia",
        "AcreditarPlanTransaccionalTipologia", "CoordinarActualizacionTipologia", "AcreditarResultadoSqlTipologia",
        "AcreditarRecuperacionSqlTipologia", "ConsultarUbicacionesRecuperacionTipologia"
    };
    private static readonly HashSet<string> Campos = new(StringComparer.Ordinal)
    { "Contexto", "NombreGabinete", "IdTipologiaDocumental", "IdTareaWf", "IdRutaWf", "Radicado", "Tipo", "idDocumento" };

    /// <summary>Recibe el logger para publicar únicamente contexto controlado y correlacionado.</summary>
    /// <param name="logger">Logger de la factoría; nunca recibe la excepción como argumento.</param>
    public ErrorActualizacionTipologiaFactory(ILogger<ErrorActualizacionTipologiaFactory> logger)
    {
        _logger = logger;
    }

    /// <summary>Construye el error público, conservando la causa original en memoria y excluyendo su texto antes de truncar.</summary>
    /// <param name="codigo">Código decidido por el coordinador tras resolver los efectos de la operación.</param>
    /// <param name="requestId">Identificador de correlación del servidor.</param>
    /// <param name="etapa">Etapa controlada del punto de captura.</param>
    /// <param name="operacion">Operación controlada del punto de captura.</param>
    /// <param name="duracionMs">Duración medida de la operación.</param>
    /// <param name="usuarioId">Identidad acreditada disponible para el log.</param>
    /// <param name="causa">Cadena interna original, sin mutarla ni enviarla al serializador/logger.</param>
    /// <param name="campo">Campo conocido del contrato para errores de validación.</param>
    /// <returns>HTTP y AppResponses con Code/UserMessage/RequestId y diagnóstico seguro.</returns>
    public ErrorHttpActualizacionTipologia CrearRespuestaError(string codigo, string? requestId, string etapa,
        string operacion, long duracionMs, int? usuarioId = null, Exception? causa = null, string? campo = null)
    {
        var descriptor = !string.IsNullOrWhiteSpace(codigo) && Catalogo.TryGetValue(codigo, out var conocido)
            ? conocido : Catalogo[Inesperado];
        var correlacion = !string.IsNullOrWhiteSpace(requestId)
            && Regex.IsMatch(requestId, @"\A[A-Za-z0-9._:\-]{1,100}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
            ? requestId : Guid.NewGuid().ToString("N");
        var fallo = BuscarCausaTipologia(causa);
        var etapaSegura = Etapas.Contains(fallo?.Etapa ?? etapa) ? fallo?.Etapa ?? etapa : null;
        var operacionSegura = Operaciones.Contains(fallo?.Operacion ?? operacion) ? fallo?.Operacion ?? operacion : null;
        var codigoTecnico = ResolverCodigoTecnicoSeguro(causa, fallo);
        // Sanitización por proyección controlada: Message/MensajeInterno, SQL, rutas y datos del usuario quedan excluidos.
        var detalleSeguro = descriptor.TechnicalMessage;
        if (detalleSeguro.Length > 300) detalleSeguro = detalleSeguro[..300];
        var respuesta = new AppResponses<ActualizarTipologiaDocumentalResponseDto>
        {
            success = false, message = descriptor.Code, data = null!,
            errors = [new AppError
            {
                Type = descriptor.Type, Code = descriptor.Code, Message = descriptor.Code, UserMessage = descriptor.UserMessage,
                Field = descriptor.Type == "Validation" && campo is not null && Campos.Contains(campo) ? campo : null
            }],
            meta = new AppMeta
            {
                RequestId = correlacion, ResponseVersion = "1.0", Status = "error", Total = 0,
                Metadata = new()
                {
                    ["Stage"] = etapaSegura, ["Operation"] = operacionSegura,
                    ["TechnicalCode"] = codigoTecnico, ["TechnicalDetail"] = detalleSeguro
                }
            }
        };
        if (fallo?.FallosSecundarios.Count > 0)
            respuesta.meta!.Metadata!["SecondaryFailureCount"] = fallo.FallosSecundarios.Count;
        try
        {
            _logger.LogWarning("tipologias.actualizacion requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId} technicalCode={TechnicalCode}",
                correlacion, etapaSegura, operacionSegura, descriptor.Code, "error", Math.Max(0, duracionMs), usuarioId, codigoTecnico);
        }
        catch (Exception)
        {
            // Un fallo secundario del proveedor de logging no reemplaza la causa funcional ni se expone crudo.
            respuesta.meta!.Metadata!["LoggingStatus"] = "unavailable";
        }
        return new(descriptor.HttpStatus, respuesta);
    }

    /// <summary>Obtiene el contexto tipado conservado por las capas, sin inspeccionar mensajes crudos.</summary>
    /// <param name="causa">Cadena original recibida.</param>
    /// <returns>Primer fallo tipado disponible o null si la causa es desconocida.</returns>
    private static FalloActualizacionTipologiaException? BuscarCausaTipologia(Exception? causa)
    {
        for (var profundidad = 0; causa is not null && profundidad < 32; profundidad++, causa = causa.InnerException)
            if (causa is FalloActualizacionTipologiaException fallo) return fallo;
        return null;
    }

    /// <summary>Publica únicamente códigos acreditados del proveedor o una categoría de parser/IO comprobada.</summary>
    /// <param name="causa">Cadena conservada en memoria.</param>
    /// <param name="fallo">Fallo tipado con código acreditado o null.</param>
    /// <returns>Código disponible seguro; null expresa desconocimiento, sin usar el código funcional como supuesta causa.</returns>
    private static string? ResolverCodigoTecnicoSeguro(Exception? causa, FalloActualizacionTipologiaException? fallo)
    {
        if (fallo?.CodigoTecnico is { } conocido
            && Regex.IsMatch(conocido, @"\A[0-9]{1,8}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))) return conocido;
        for (var profundidad = 0; causa is not null && profundidad < 32; profundidad++, causa = causa.InnerException)
        {
            if (causa is MySqlException mysql) return mysql.Number.ToString(CultureInfo.InvariantCulture);
            if (causa is System.Text.Json.JsonException) return "JSON_INVALID";
            if (causa is XmlException) return "XML_INVALID";
            if (causa is IOException io) return "IO_" + io.HResult.ToString("X8", CultureInfo.InvariantCulture);
        }
        return null;
    }

    /// <summary>Reutiliza el descriptor existente con semántica propia del catálogo nuevo, sin cambiar GET.</summary>
    /// <param name="codigo">Código público estable de actualización.</param>
    /// <param name="estadoHttp">Estado definido en el contrato 06.</param>
    /// <param name="mensajeUsuario">Mensaje funcional sin datos del documento.</param>
    /// <param name="detalleTecnico">Descripción técnica controlada, previa a cualquier límite de longitud.</param>
    /// <returns>Descriptor reutilizable por la factoría de actualización.</returns>
    private static TipologiasDocumentalesErrorDescriptor CrearDescriptor(string codigo, int estadoHttp,
        string mensajeUsuario, string detalleTecnico)
        => new()
        {
            Code = codigo, HttpStatus = estadoHttp, Type = estadoHttp >= 500 ? "Technical"
                : estadoHttp is 400 or 406 or 415 ? "Validation" : "Business",
            UserMessage = mensajeUsuario, TechnicalMessage = detalleTecnico, MetaStatus = "error"
        };
}
