using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Radicacion.Radicados.Autocomplete;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Models.Models.Radicacion.Radicados.Autocomplete;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.Radicados.Autocomplete;
using MiApp.Services.Service.Radicacion.Radicados.Autocomplete.Errors;
using MiApp.Services.Service.Radicacion.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;
namespace MiApp.Services.Service.Radicacion.Radicados.Autocomplete;

/// <summary>Orquesta reglas del contrato nuevo sin acoplarse a filtros configurables de Consulta Previa.</summary>
public sealed class BusquedaRadicadosService : IBusquedaRadicadosService
{
    private readonly IResolucionDocumentoRadicacionService _resolucion;
    private readonly IBusquedaRadicadosRepository _repositorio;
    private readonly ErroresSugerenciasRadicados _errores;
    private readonly ILogger<BusquedaRadicadosService> _logger;

    /// <summary>Compone resolución compartida, lectura propia y diagnóstico exclusivo de la nueva capacidad.</summary>
    /// <param name="resolucion">Resolver compartido de SCRUM-491/496.</param>
    /// <param name="repositorio">Consulta documental acotada al lote.</param>
    /// <param name="errores">Proyección segura del catálogo nuevo.</param>
    /// <param name="logger">Eventos de operación sin texto de búsqueda ni contenido documental.</param>
    public BusquedaRadicadosService(IResolucionDocumentoRadicacionService resolucion, IBusquedaRadicadosRepository repositorio,
        ErroresSugerenciasRadicados errores, ILogger<BusquedaRadicadosService> logger)
    { _resolucion = resolucion; _repositorio = repositorio; _errores = errores; _logger = logger; }

    /// <summary>Valida selección y dirección antes de consultar sugerencias documentales acotadas.</summary>
    /// <param name="solicitud">Request nuevo de lectura; nulo produce error funcional.</param>
    /// <param name="aliasDa">Alias obtenido de claims autenticados.</param>
    /// <param name="usuarioId">Actor positivo compatible con el resolver existente.</param>
    /// <param name="requestId">Correlación HTTP normalizada.</param>
    /// <param name="cancellationToken">Cancelación propagada entre etapas.</param>
    /// <returns>Contrato v1 completo de éxito/fallo, sin alterar otras APIs.</returns>
    public async Task<AppResponses<ResultadoSugerenciasRadicadosDto>> BuscarSugerenciasRadicadosAsync(
        SolicitudSugerenciasRadicadosDto? solicitud, string aliasDa, int usuarioId, string? requestId, CancellationToken cancellationToken)
    {
        var reloj = Stopwatch.StartNew();
        var diagnostico = new DatabaseOperationDiagnostics();
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var invalida = ValidarSolicitudSugerenciasRadicados(solicitud);
            if (invalida is not null) return _errores.CrearErrorSugerenciasRadicados(invalida, correlacion,
                codigoTecnico: invalida switch { "PLANTILLA_INVALIDA" => "PLANTILLA_FUERA_RANGO", "TEXTO_INVALIDO" => "LONGITUD_TEXTO_INVALIDA",
                    "TIPO_INVALIDO" => "DIRECCION_INCOMPATIBLE", "LIMITE_INVALIDO" => "LIMITE_FUERA_RANGO", _ => "SOLICITUD_NO_LEGIBLE" }, usuarioId: usuarioId > 0 ? usuarioId : null, duracionMs: reloj.ElapsedMilliseconds);
            if (string.IsNullOrWhiteSpace(aliasDa) || usuarioId <= 0)
                return _errores.CrearErrorSugerenciasRadicados("CONTEXTO_INVALIDO", correlacion, codigoTecnico: "CONTEXTO_NO_ACREDITADO", duracionMs: reloj.ElapsedMilliseconds);
            if (solicitud!.IdPlantilla > int.MaxValue)
                return _errores.CrearErrorSugerenciasRadicados("PLANTILLA_NO_ENCONTRADA", correlacion, codigoTecnico: "PLANTILLA_INEXISTENTE", usuarioId: usuarioId, duracionMs: reloj.ElapsedMilliseconds);
            var tipo = solicitud.Tipo!.Trim().ToLowerInvariant();
            var direccion = tipo == "entrante" ? DireccionPlantillaRadicacion.Entrante : DireccionPlantillaRadicacion.Saliente;
            var tabla = await _resolucion.ResolverTablaPlantillaRadicacionAsync((int)solicitud.IdPlantilla!.Value, aliasDa,
                usuarioId, correlacion, cancellationToken: cancellationToken, diagnostico: diagnostico);
            cancellationToken.ThrowIfCancellationRequested();
            if (!tabla.success || tabla.data is null)
            {
                var codigoOrigen = tabla.errors?.OfType<AppError>().FirstOrDefault()?.Code;
                var codigo = codigoOrigen == "DOCUMENTAL_PLANTILLA_NO_ENCONTRADA" ? "PLANTILLA_NO_ENCONTRADA"
                    : codigoOrigen == "DOCUMENTAL_CONTEXTO_INVALIDO" ? "CONTEXTO_INVALIDO"
                    : codigoOrigen == "DOCUMENTAL_CONSULTA_FALLIDA" || diagnostico.Failed ? "CONSULTA_FALLIDA" : "CONFIGURACION_INVALIDA";
                return _errores.CrearErrorSugerenciasRadicados(codigo, correlacion, diagnostico,
                    codigo == "PLANTILLA_NO_ENCONTRADA" ? "PLANTILLA_INEXISTENTE" : codigo == "CONTEXTO_INVALIDO" ? "CONTEXTO_NO_ACREDITADO"
                        : codigo == "CONFIGURACION_INVALIDA" ? "ESQUEMA_NO_ACREDITADO" : null,
                    usuarioId, reloj.ElapsedMilliseconds);
            }
            if (tabla.data.Direccion != direccion)
                return _errores.CrearErrorSugerenciasRadicados("TIPO_INVALIDO", correlacion, codigoTecnico: "DIRECCION_INCOMPATIBLE", usuarioId: usuarioId, duracionMs: reloj.ElapsedMilliseconds);
            var operativa = await _resolucion.ResolverPlantillaOperativaRadicacionAsync(aliasDa, direccion, usuarioId, correlacion,
                cancellationToken: cancellationToken, diagnostico: diagnostico);
            cancellationToken.ThrowIfCancellationRequested();
            if (!operativa.success || operativa.data is null)
            {
                var motivoOperativo = operativa.meta?.Metadata?.GetValueOrDefault("TechnicalCode") as string;
                var configuracionInvalida = motivoOperativo is "PLANTILLA_SIN_ACTIVA" or "PLANTILLA_ACTIVAS_MULTIPLES"
                    or "PLANTILLA_MARCA_INCOHERENTE" or "PLANTILLA_METADATA_INVALIDA"
                    or "PLANTILLA_DIRECCION_INVALIDA" or "PLANTILLA_SELECCION_INCOMPATIBLE";
                var codigo = motivoOperativo == "PLANTILLA_CONTEXTO_INVALIDO" ? "CONTEXTO_INVALIDO"
                    : configuracionInvalida ? "CONFIGURACION_INVALIDA" : "CONSULTA_FALLIDA";
                return _errores.CrearErrorSugerenciasRadicados(codigo, correlacion, diagnostico,
                    configuracionInvalida || codigo == "CONTEXTO_INVALIDO" ? motivoOperativo : null, usuarioId, reloj.ElapsedMilliseconds);
            }
            if (operativa.data.id_Plantilla != tabla.data.IdPlantilla || !tabla.data.Activa)
                return _errores.CrearErrorSugerenciasRadicados("TIPO_INVALIDO", correlacion, codigoTecnico: "DIRECCION_INCOMPATIBLE", usuarioId: usuarioId, duracionMs: reloj.ElapsedMilliseconds);
            var limite = solicitud.Limite;
            var lote = await _repositorio.ConsultarCoincidenciasRadicadosAsync(new() { Plantilla = tabla.data,
                TextoConsecutivo = solicitud.Texto!.Trim(), LimiteResultados = limite }, aliasDa, diagnostico, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (lote.Motivo != MotivoResolucionDocumental.Ninguno || diagnostico.Failed)
            {
                var codigo = lote.Motivo switch {
                    MotivoResolucionDocumental.IdentidadInconsistente or MotivoResolucionDocumental.ReferenciaAmbigua or MotivoResolucionDocumental.ReferenciaHuerfana => "IDENTIDAD_INCONSISTENTE",
                    MotivoResolucionDocumental.EsquemaIncompatible or MotivoResolucionDocumental.TablaNoPermitida => "CONFIGURACION_INVALIDA",
                    MotivoResolucionDocumental.ContextoInvalido => "CONTEXTO_INVALIDO",
                    _ => "CONSULTA_FALLIDA" };
                return _errores.CrearErrorSugerenciasRadicados(codigo, correlacion, diagnostico,
                    codigo == "IDENTIDAD_INCONSISTENTE" ? "IDENTIDAD_NO_UNICA" : codigo == "CONFIGURACION_INVALIDA" ? "ESQUEMA_NO_ACREDITADO" : codigo == "CONTEXTO_INVALIDO" ? "CONTEXTO_NO_ACREDITADO" : null,
                    usuarioId, reloj.ElapsedMilliseconds);
            }
            var items = lote.Coincidencias.Take(limite).Select(r => new SugerenciaRadicadoDto {
                IdRadicado = r.IdDocumento, IdPlantilla = r.IdPlantilla, Radicado = r.ConsecutivoRadicado, Label = r.ConsecutivoRadicado,
                Tipo = tipo, Asunto = NormalizarContextoDocumental(r.AsuntoDocumental), Remitente = NormalizarContextoDocumental(r.RemitenteDocumental),
                FechaRadicacion = r.FechaRadicacion?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) }).ToArray();
            _logger.LogInformation("stage=consulta operation=ConsultarSugerenciasRadicados errorCode={ErrorCode} metaStatus=ok durationMs={DurationMs} usuarioId={UsuarioId} requestId={RequestId}",
                null, reloj.ElapsedMilliseconds, usuarioId, correlacion);
            return new() { success = true, message = "Consulta de radicados realizada.", data = new() { Items = items, HasMore = lote.Coincidencias.Count > limite },
                meta = new() { Total = items.Length, Page = 1, PageSize = limite, Status = "ok", RequestId = correlacion, ResponseVersion = "1.0" }, errors = [] };
        }
        catch (OperationCanceledException) { throw; }
        catch (DatabaseOperationDiagnosticException fallo)
        { return _errores.CrearErrorSugerenciasRadicados("CONSULTA_FALLIDA", correlacion, fallo.Diagnostic, usuarioId: usuarioId, duracionMs: reloj.ElapsedMilliseconds); }
        catch (Exception causa)
        { diagnostico.Capture("buscar-sugerencias-radicados", causa); return _errores.CrearErrorSugerenciasRadicados("CONSULTA_FALLIDA", correlacion, diagnostico, usuarioId: usuarioId, duracionMs: reloj.ElapsedMilliseconds); }
    }

    /// <summary>Valida tipos ya enlazados y rangos públicos sin consultar dependencias documentales.</summary>
    /// <param name="solicitud">Objeto nuevo, nulo si no existe cuerpo válido.</param>
    /// <returns>Sufijo público de error o nulo para solicitud válida.</returns>
    private static string? ValidarSolicitudSugerenciasRadicados(SolicitudSugerenciasRadicadosDto? solicitud)
    {
        if (solicitud is null) return "SOLICITUD_INVALIDA";
        if (solicitud.IdPlantilla is null or <= 0 or > 9007199254740991) return "PLANTILLA_INVALIDA";
        if (solicitud.Texto?.Trim().Length is not (>= 2 and <= 60)) return "TEXTO_INVALIDO";
        if (solicitud.Tipo?.Trim().ToLowerInvariant() is not ("entrante" or "saliente")) return "TIPO_INVALIDO";
        if (solicitud.Limite is < 1 or > 20) return "LIMITE_INVALIDO";
        return null;
    }

    /// <summary>Normaliza sólo ausencia o blancos sin truncar el contexto documental.</summary>
    /// <param name="valor">Texto persistido del campo de contexto.</param>
    /// <returns>Nulo si no hay contenido; en otro caso conserva íntegro el valor original.</returns>
    private static string? NormalizarContextoDocumental(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor;
}
