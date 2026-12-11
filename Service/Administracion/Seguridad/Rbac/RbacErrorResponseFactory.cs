using System.Diagnostics;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Administracion.Seguridad.Rbac;
using MiApp.Repository.Repositorio.DataAccess;
using Microsoft.Extensions.Logging;

namespace MiApp.Services.Service.Administracion.Seguridad.Rbac;

/// <summary>Contrato de proyección controlada de errores HTTP y correlación administrativa.</summary>
public interface IRbacErrorResponseFactory
{
    /// <summary>Conserva la causa internamente y proyecta únicamente código/mensaje/diagnóstico seguros.</summary>
    /// <param name="causa">Causa interna de la operación.</param>
    /// <param name="requestId">Correlación del servidor.</param>
    /// <param name="durationMs">Duración observada.</param>
    /// <param name="actorId">Actor acreditado cuando está disponible.</param>
    /// <returns>Estado HTTP y envelope público compatible.</returns>
    RbacRespuestaHttp CrearRespuestaErrorAdministrativoRbac(Exception causa, string requestId, long durationMs, uint? actorId = null);
}

/// <summary>Respuesta compatible y estado HTTP propios del recorrido administrativo.</summary>
/// <param name="EstadoHttp">Estado HTTP efectivo.</param>
/// <param name="Respuesta">Envelope serializable sin causas internas.</param>
public sealed record RbacRespuestaHttp(int EstadoHttp, AppResponses<object> Respuesta);

/// <summary>Descriptor controlado con separación de código funcional y mensaje de usuario.</summary>
/// <param name="EstadoHttp">Estado del contrato.</param>
/// <param name="UserMessage">Mensaje funcional seguro.</param>
public sealed record RbacErrorDescriptor(int EstadoHttp, string UserMessage);

/// <summary>Catálogo cerrado; no acepta mensajes de proveedor como contenido público.</summary>
public static class RbacErrorCatalog
{
    public static IReadOnlyDictionary<string, RbacErrorDescriptor> Errores { get; } = new Dictionary<string, RbacErrorDescriptor> {
        ["RBAC_NO_AUTENTICADO"] = new(401, "Debe autenticarse para consultar la administración."),
        ["RBAC_OPERACION_NO_AUTORIZADA"] = new(403, "No tiene autorización vigente para esta operación."),
        ["RBAC_DELEGACION_NO_PERMITIDA"] = new(403, "La delegación solicitada no está permitida."),
        ["RBAC_DEPENDENCIA_NO_DISPONIBLE"] = new(503, "No fue posible consultar la información administrativa."),
        ["RBAC_RESULTADO_INCIERTO"] = new(503, "No se pudo confirmar el resultado de la operación."),
        ["RBAC_RECURSO_NO_ENCONTRADO"] = new(404, "No existe el recurso administrativo solicitado."),
        ["RBAC_SOLICITUD_INVALIDA"] = new(400, "Revise los parámetros de la consulta."),
        ["RBAC_ESTADO_EN_CONFLICTO"] = new(409, "La operación no coincide con el estado o la clave registrados."),
        ["RBAC_OPERACION_FALLIDA"] = new(500, "No fue posible completar la operación administrativa.")
    };
}

/// <summary>Proyecta únicamente diagnósticos controlados y conserva la cadena internamente sin serializarla.</summary>
/// <param name="logger">Registro estructurado sin excepción cruda, SQL, motivos o datos personales.</param>
public sealed class RbacErrorResponseFactory(ILogger<RbacErrorResponseFactory> logger) : IRbacErrorResponseFactory
{
    /// <summary>Construye un error Production compatible; precisa código existente y conflictos de estado/impacto acreditados, sin inventar causas ni exponer valores no canónicos, y registra la correlación pública.</summary>
    /// <param name="causa">Excepción interna original o diagnóstico compuesto.</param>
    /// <param name="requestId">Correlación generada por el servidor.</param>
    /// <param name="durationMs">Duración observada de la operación.</param>
    /// <param name="actorId">Actor acreditado, si llegó a resolverse.</param>
    /// <returns>Estado y envelope público sin copiar mensajes ni valores sensibles de la causa.</returns>
    public RbacRespuestaHttp CrearRespuestaErrorAdministrativoRbac(Exception causa, string requestId, long durationMs, uint? actorId = null)
    {
        if (string.IsNullOrWhiteSpace(requestId) || requestId.Length > 64
            || !requestId.All(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or ':' or '-' or '.'))
            requestId = Guid.NewGuid().ToString("N");
        var cadena = new List<Exception>();
        for (Exception? e = causa; e is not null && cadena.Count < 32; e = e.InnerException) cadena.Add(e);
        var funcional = cadena.OfType<RbacAdministracionException>().FirstOrDefault();
        var diagnostico = cadena.OfType<DatabaseOperationDiagnosticException>().FirstOrDefault()?.Diagnostic;
        var codigo = diagnostico is { CommitAttempted: true, CommitConfirmed: false } ? "RBAC_RESULTADO_INCIERTO"
            : funcional?.Codigo ?? "RBAC_OPERACION_FALLIDA";
        if (!RbacErrorCatalog.Errores.TryGetValue(codigo, out var descriptor))
        { codigo = "RBAC_OPERACION_FALLIDA"; descriptor = RbacErrorCatalog.Errores[codigo]; }
        var commitIncierto = diagnostico is { CommitAttempted: true, CommitConfirmed: false };
        var etapa = commitIncierto ? "commit" : funcional?.Etapa ?? "frontera";
        var operacion = commitIncierto ? "confirmar_unidad" : funcional?.Operacion ?? "consultar_rbac";
        var tecnico = funcional is null ? "CAUSE_UNCLASSIFIED" : funcional.InnerException is null ? "NO_ADDITIONAL_CAUSE" : "DEPENDENCY_CAUSE_AVAILABLE";
        var detalle = funcional is null ? "La causa no está clasificada para exposición pública."
            : funcional.InnerException is null ? "No hay una causa técnica adicional disponible para exposición."
            : "La dependencia produjo un fallo; su detalle original se conserva internamente.";
        if (funcional?.Data["rbac.engine.error_code"] is int codigoResultado && codigoResultado!=0)
        { tecnico="ENGINE_"+codigoResultado; detalle="El motor de datos devolvió un fallo con código técnico disponible."; }
        else if (funcional?.Data["rbac.engine.error_kind"] is int tipoResultado && tipoResultado!=0)
        { tecnico=tipoResultado==1 ? "ENGINE_DUPLICATE_KEY" : "ENGINE_RESULT_FAILED"; detalle="El motor de datos informó un resultado fallido clasificado."; }
        var proveedor = cadena.FirstOrDefault(e => e.GetType().FullName == "MySql.Data.MySqlClient.MySqlException");
        if (proveedor?.GetType().GetProperty("Number")?.GetValue(proveedor) is int numero && numero > 0)
        { tecnico = "MYSQL_" + numero; detalle = "El proveedor MySQL rechazó o no pudo completar la operación."; }
        var mensajeUsuario = descriptor.UserMessage;
        if (!commitIncierto && funcional is { Codigo: "RBAC_ESTADO_EN_CONFLICTO", Etapa: "concurrencia", Operacion: "crear_perfil", InnerException: null })
        {
            mensajeUsuario = "Ya existe un perfil con ese código. Use un código diferente para crear el perfil.";
            tecnico = "RBAC_PERFIL_CODIGO_EXISTENTE";
            detalle = "La comprobación previa encontró un perfil con un código equivalente en la base de datos. No se creó otro perfil.";
        }
        if (!commitIncierto && funcional is { Codigo: "RBAC_ESTADO_EN_CONFLICTO", Etapa: "concurrencia", Operacion: "comparar_metadatos", InnerException: null })
        {
            mensajeUsuario = "Los datos esperados de nombre o descripción no coinciden con el perfil actual. Vuelva a cargarlo y revise los cambios antes de guardar.";
            tecnico = "RBAC_METADATOS_ESPERADOS_DESACTUALIZADOS";
            detalle = "NombreEsperado o DescripcionEsperada no coincide con el valor vigente. No se modificó el perfil ni se registró el comando.";
        }
        if (!commitIncierto && funcional is { Codigo: "RBAC_ESTADO_EN_CONFLICTO", Etapa: "concurrencia", Operacion: "comparar_revision", InnerException: null })
        {
            if (funcional.Data["rbac.conflict.reason"] is "estado_esperado"
                && funcional.Data["rbac.conflict.resource"] is string recurso && recurso is "perfil" or "usuario_perfil"
                && funcional.Data["rbac.conflict.expected"] is string esperado && esperado is "ausente" or "activo" or "inactivo"
                && funcional.Data["rbac.conflict.actual"] is string actual && actual is "ausente" or "activo" or "inactivo"
                && esperado != actual)
            {
                var actualVisible = recurso == "perfil" ? actual : actual switch { "activo" => "activa", "inactivo" => "inactiva", _ => "ausente" };
                var esperadoVisible = recurso == "perfil" ? esperado : esperado switch { "activo" => "activa", "inactivo" => "inactiva", _ => "ausente" };
                mensajeUsuario = recurso == "perfil"
                    ? $"El perfil está {actualVisible}, pero se esperaba {esperadoVisible}. Vuelva a consultar el perfil y revise el impacto antes de confirmar."
                    : $"La asignación está {actualVisible}, pero se esperaba {esperadoVisible}. Vuelva a consultar el vínculo y revise el impacto antes de confirmar.";
                tecnico = "RBAC_ESTADO_ESPERADO_DESACTUALIZADO";
                detalle = $"El estado esperado '{esperado}' no coincide con el estado vigente '{actual}'. No se aplicaron cambios.";
            }
            else if (funcional.Data["rbac.conflict.reason"] is "huella_impacto")
            {
                mensajeUsuario = "La información usada para revisar el impacto cambió. Vuelva a consultar el perfil y revise el impacto antes de confirmar.";
                tecnico = "RBAC_REVISION_IMPACTO_DESACTUALIZADA";
                detalle = "El estado esperado coincide, pero la huella de impacto recibida no coincide con la revisión vigente. No se aplicaron cambios.";
            }
        }
        if (!commitIncierto && funcional is { Codigo: "RBAC_SOLICITUD_INVALIDA", Etapa: "validacion", InnerException: null })
        {
            (string Codigo, string Mensaje, string Detalle)? validacion = (funcional.Operacion, funcional.Data["rbac.validation.reason"] as string) switch
            {
                ("validar_clave", "clave_ausente") => ("RBAC_CLAVE_IDEMPOTENCIA_AUSENTE",
                    "Falta la clave de idempotencia. Envíe el encabezado Idempotency-Key con un UUID válido para esta operación.",
                    "El encabezado Idempotency-Key está ausente o vacío. La solicitud se rechazó antes de acceder a persistencia."),
                ("validar_clave", "clave_invalida") => ("RBAC_CLAVE_IDEMPOTENCIA_INVALIDA",
                    "La clave de idempotencia no es válida. Envíe Idempotency-Key como UUID con guiones, distinto de cero.",
                    "Idempotency-Key debe tener formato UUID D y ser distinto del UUID cero. No se publica el valor recibido."),
                ("validar_intencion", "motivo_ausente") => ("RBAC_MOTIVO_OBLIGATORIO",
                    "El motivo es obligatorio. Escriba una explicación de la operación antes de confirmar.",
                    "Motivo está vacío, es nulo o solo contiene espacios. La solicitud se rechazó antes de acceder a persistencia."),
                ("validar_intencion", "motivo_largo") => ("RBAC_MOTIVO_DEMASIADO_LARGO",
                    "El motivo supera los 250 caracteres. Reduzca la explicación y vuelva a confirmar.",
                    "Motivo excede el máximo permitido de 250 caracteres. No se publica su contenido."),
                ("validar_intencion", "motivo_caracteres") => ("RBAC_MOTIVO_CARACTERES_INVALIDOS",
                    "El motivo contiene caracteres que el sistema no admite. Quite símbolos no compatibles, como emojis, y caracteres nulos.",
                    "Motivo debe ser representable en latin1 y no contener caracteres nulos. No se publica su contenido."),
                _ => null
            };
            if (validacion is { } causaValidacion)
            {
                tecnico = causaValidacion.Codigo;
                mensajeUsuario = causaValidacion.Mensaje;
                detalle = causaValidacion.Detalle;
            }
        }
        // La proyección usa un vocabulario cerrado; no incorpora ex.Message y por tanto no filtra después de truncar.
        var metadata = new Dictionary<string, object?> { ["Stage"] = etapa, ["Operation"] = operacion,
            ["TechnicalCode"] = tecnico, ["TechnicalDetail"] = detalle };
        if (diagnostico is not null) {
            metadata["CommitAttempted"] = diagnostico.CommitAttempted;
            metadata["CommitConfirmed"] = diagnostico.CommitConfirmed;
            metadata["SecondaryFailure"] = diagnostico.Secondary.Count > 0;
        }
        logger.LogWarning("RBAC requestId={RequestId} stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId}",
            requestId, etapa, operacion, codigo, "error", durationMs, actorId);
        return new(descriptor.EstadoHttp, new AppResponses<object> { success = false, message = codigo, data = null!,
            meta = new() { Status = "error", RequestId = requestId, Metadata = metadata },
            errors = [new AppError { Code = codigo, Type = "Rbac", Message = codigo, UserMessage = mensajeUsuario }] });
    }
}
