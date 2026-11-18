using System.Data.Common;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Radicados.Autocomplete;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
using MySql.Data.MySqlClient;

namespace MiApp.Services.Service.Radicacion.Radicados.Autocomplete.Errors;

/// <summary>Proyecta causa disponible mediante descripciones controladas, sin leer ni truncar mensajes sensibles.</summary>
public sealed class ErroresSugerenciasRadicados
{
    private readonly ILogger<ErroresSugerenciasRadicados> _logger;

    /// <summary>Compone el destino existente de eventos estructurados sin almacenar datos documentales.</summary>
    /// <param name="logger">Logger de la capacidad nueva, también activo en Production.</param>
    public ErroresSugerenciasRadicados(ILogger<ErroresSugerenciasRadicados> logger) => _logger = logger;

    /// <summary>Construye fallo v1 preservando causa en el diagnóstico servidor y correlación segura.</summary>
    /// <param name="codigo">Sufijo controlado del catálogo v1.</param>
    /// <param name="requestId">Correlación normalizada de la solicitud.</param>
    /// <param name="diagnostico">Causa principal/secundarias internas; nunca se serializa.</param>
    /// <param name="codigoTecnico">Motivo controlado conocido de validación/configuración o nulo.</param>
    /// <param name="usuarioId">Actor autenticado resuelto, si existe.</param>
    /// <param name="duracionMs">Duración observada de la operación.</param>
    /// <returns>AppResponses con error funcional y metadata segura, sin cadena de excepciones pública.</returns>
    public AppResponses<ResultadoSugerenciasRadicadosDto> CrearErrorSugerenciasRadicados(string codigo,
        string? requestId, DatabaseOperationDiagnostics? diagnostico = null, string? codigoTecnico = null,
        int? usuarioId = null, long duracionMs = 0)
    {
        var causa = ProyectarCausaTecnicaSugerencias(diagnostico?.Cause);
        if (causa.NoDisponible && codigo == "CONSULTA_FALLIDA") codigo = "DEPENDENCIA_NO_DISPONIBLE";
        var descriptor = CatalogoErroresSugerenciasRadicados.ConsultarDescriptorErrorSugerencias(codigo);
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        var codigoPublico = CatalogoErroresSugerenciasRadicados.Prefijo + codigo;
        var etapa = descriptor.EstadoHttp == 400 ? "validacion" : "consulta";
        var operacion = descriptor.EstadoHttp == 400 ? "ValidarSolicitudAutocompleteRadicados" : "ConsultarSugerenciasRadicados";
        // Sólo motivos internos constantes permiten diagnóstico lógico. Nunca copiar metadata heredada sin acreditar.
        var detalleMotivo = codigoTecnico switch {
            "SOLICITUD_NO_LEGIBLE" => "El cuerpo JSON o uno de sus tipos no cumple el contrato de la solicitud.",
            "PLANTILLA_FUERA_RANGO" => "El identificador debe ser un entero positivo seguro de JavaScript.",
            "LONGITUD_TEXTO_INVALIDA" => "La longitud del texto normalizado está fuera del rango admitido.",
            "DIRECCION_INCOMPATIBLE" => "La dirección solicitada no coincide con la selección operativa acreditada.",
            "LIMITE_FUERA_RANGO" => "El límite debe ser entero entre uno y veinte; null explícito no está permitido.",
            "CONTEXTO_NO_ACREDITADO" => "No se acreditó el alias o actor requerido para esta consulta.",
            "PLANTILLA_INEXISTENTE" => "No existe una plantilla con el identificador explícito en el contexto aplicable.",
            "ESQUEMA_NO_ACREDITADO" => "La tabla, dirección o columnas requeridas no corresponden al esquema reconocido.",
            "IDENTIDAD_NO_UNICA" => "La identidad documental o su referencia no es única y concordante.",
            "PLANTILLA_SIN_ACTIVA" => "No existe una plantilla activa para la dirección solicitada.",
            "PLANTILLA_ACTIVAS_MULTIPLES" => "Existe más de una plantilla activa para la dirección solicitada.",
            "PLANTILLA_MARCA_INCOHERENTE" => "La única plantilla activa no está marcada como predeterminada.",
            "PLANTILLA_METADATA_INVALIDA" => "La identidad o tabla configurada para la plantilla es inválida.",
            "PLANTILLA_DIRECCION_INVALIDA" => "La dirección documental configurada no está reconocida.",
            "PLANTILLA_CONTEXTO_INVALIDO" => "No se pudo resolver el contexto autenticado de la selección.",
            "PLANTILLA_SELECCION_INCOMPATIBLE" => "La configuración recibida no corresponde a la dirección y estado solicitados.",
            _ => null };
        var motivoSeguro = detalleMotivo is null ? null : codigoTecnico;
        var estado = descriptor.EstadoHttp == 503 ? "dependency-unavailable" : "error";
        try
        {
            _logger.LogWarning("stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId} requestId={RequestId}",
                etapa, operacion, codigoPublico, estado, duracionMs, usuarioId, correlacion);
        }
        catch (Exception secundaria) { diagnostico?.CaptureSecondary("registrar-error-sugerencias-radicados", secundaria); }
        return new() {
            success = false, message = descriptor.Mensaje, data = null!,
            errors = [new AppError { Type = descriptor.Tipo, Code = codigoPublico, Field = descriptor.Campo,
                Message = descriptor.Mensaje, UserMessage = descriptor.Mensaje }],
            meta = new() { RequestId = correlacion, Status = estado, ResponseVersion = "1.0",
                Metadata = new() { ["Stage"] = etapa, ["Operation"] = operacion,
                    ["TechnicalCode"] = motivoSeguro ?? causa.Codigo,
                    ["TechnicalDetail"] = detalleMotivo ?? causa.Detalle } }
        };
    }

    /// <summary>Proyecta exclusivamente tipo y códigos numéricos conocidos de la cadena principal.</summary>
    /// <param name="causa">Causa interna disponible, sin consultar Message/ToString/Data.</param>
    /// <returns>Código seguro si existe, detalle controlado y clasificación acreditada de indisponibilidad.</returns>
    private static (string? Codigo, string Detalle, bool NoDisponible) ProyectarCausaTecnicaSugerencias(Exception? causa)
    {
        for (var nivel = 0; causa is not null && nivel < 8; nivel++, causa = causa.InnerException)
        {
            if (causa is SocketException socket && socket.SocketErrorCode is SocketError.ConnectionRefused or SocketError.HostUnreachable or SocketError.NetworkUnreachable)
                return ("DEPENDENCIA_CONEXION_NO_DISPONIBLE", "No se pudo establecer comunicación con la dependencia.", true);
            if (causa is DbException proveedor)
            {
                var numero = proveedor is MySqlException mysql ? mysql.Number : proveedor.ErrorCode;
                return ("DB_" + numero.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "La dependencia informó un fallo identificado durante la lectura.",
                    proveedor is MySqlException && numero is (1040 or 1042 or 2002 or 2003));
            }
            if (causa is TimeoutException)
                return ("TIEMPO_LECTURA_AGOTADO", "Se agotó el tiempo de una lectura; no se acreditó indisponibilidad de la dependencia.", false);
        }
        return (null, "No se dispone de una causa técnica más precisa.", false);
    }

    /// <summary>Resuelve el estado HTTP desde el catálogo propio sin interpretar textos del proveedor.</summary>
    /// <param name="respuesta">Resultado del servicio o del filtro local.</param>
    /// <returns>200 para éxito o estado exacto del catálogo de esta capacidad.</returns>
    public static int ConsultarEstadoHttpSugerencias(AppResponses<ResultadoSugerenciasRadicadosDto> respuesta)
    {
        if (respuesta.success) return 200;
        var codigo = respuesta.errors?.OfType<AppError>().FirstOrDefault()?.Code;
        return CatalogoErroresSugerenciasRadicados.ConsultarDescriptorErrorSugerencias(
            codigo?.StartsWith(CatalogoErroresSugerenciasRadicados.Prefijo, StringComparison.Ordinal) == true
                ? codigo[CatalogoErroresSugerenciasRadicados.Prefijo.Length..] : "CONSULTA_FALLIDA").EstadoHttp;
    }
}
