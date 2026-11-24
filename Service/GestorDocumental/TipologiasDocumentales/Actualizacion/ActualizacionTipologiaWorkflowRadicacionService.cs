using System.Diagnostics;
using AutoMapper;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Respuesta de aplicación con estado HTTP explícito y contrato propio de actualización.</summary>
/// <param name="EstadoHttp">Estado acreditado por el caso de uso o el catálogo controlado.</param>
/// <param name="Respuesta">Envoltorio serializable sin excepciones ni material operativo.</param>
public sealed record ResultadoHttpActualizacionTipologia(int EstadoHttp, AppResponses<ActualizarTipologiaDocumentalResponseDto> Respuesta);

/// <summary>Expone el caso de uso al Controller manteniendo reglas y SQL en sus capas.</summary>
public interface IActualizacionTipologiaWorkflowRadicacionService
{
    /// <summary>Coordina la mutación y proyecta únicamente resultados comprobados o diagnóstico seguro.</summary>
    /// <param name="solicitud">Contrato normalizado con selección presente, incluido null explícito.</param>
    /// <param name="idDocumento">ID positivo del documento dentro del contexto acreditado.</param>
    /// <param name="requestId">Correlación generada por servidor, independiente del ID de operación.</param>
    /// <param name="cancelacion">Cancelación HTTP; el coordinador resuelve efectos iniciados por separado.</param>
    /// <returns>200 con valores persistidos/no-op, o error del catálogo con causa privada conservada hasta su proyección.</returns>
    Task<ResultadoHttpActualizacionTipologia> ActualizarTipologiaWorkflowRadicacionAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, string requestId, CancellationToken cancelacion);
}

/// <summary>Usa AutoMapper y la factoría existente para preservar causa, correlación y diagnóstico en Production.</summary>
public sealed class ActualizacionTipologiaWorkflowRadicacionService : IActualizacionTipologiaWorkflowRadicacionService
{
    private readonly ICoordinadorActualizacionTipologia _coordinador;
    private readonly IMapper _mapeador;
    private readonly IErrorActualizacionTipologiaFactory _errores;
    private readonly ICurrentUserService _usuario;
    private readonly ILogger<ActualizacionTipologiaWorkflowRadicacionService> _logger;

    /// <summary>Recibe el recorrido propio y mecanismos existentes de mapping, identidad y diagnóstico.</summary>
    /// <param name="coordinador">Acredita coherencia SQL/XML antes de devolver resultados.</param>
    /// <param name="mapeador">Proyecta el contrato público sin modelos de recuperación.</param>
    /// <param name="errores">Factoría que sanitiza antes de truncar y correlaciona respuesta/logs.</param>
    /// <param name="usuario">Identidad del principal autenticado; nunca se obtiene del cuerpo.</param>
    /// <param name="logger">Logger que recibe exclusivamente contexto controlado.</param>
    public ActualizacionTipologiaWorkflowRadicacionService(ICoordinadorActualizacionTipologia coordinador, IMapper mapeador,
        IErrorActualizacionTipologiaFactory errores, ICurrentUserService usuario, ILogger<ActualizacionTipologiaWorkflowRadicacionService> logger)
    { _coordinador = coordinador; _mapeador = mapeador; _errores = errores; _usuario = usuario; _logger = logger; }

    /// <summary>Conserva el significado de OK y códigos de error sin publicar causas o rutas crudas.</summary>
    /// <param name="solicitud">Petición normalizada y validada del endpoint nuevo.</param>
    /// <param name="idDocumento">Documento positivo solicitado.</param>
    /// <param name="requestId">Identificador seguro compartido por Controller, respuesta y logs.</param>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Resultado de aplicación con HTTP explícito; no declara rollback de un resultado incierto.</returns>
    public async Task<ResultadoHttpActualizacionTipologia> ActualizarTipologiaWorkflowRadicacionAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, string requestId, CancellationToken cancelacion)
    {
        var reloj = Stopwatch.StartNew();
        int? usuarioId = null;
        try
        {
            usuarioId = _usuario.UsuarioIdInt is > 0 ? _usuario.UsuarioIdInt : null;
            if (solicitud is null || idDocumento <= 0) throw new FalloActualizacionTipologiaException("TIPDOC-UPD-REQUEST-INVALID", "binding", "LeerSolicitudActualizacionTipologia");
            var resultado = await _coordinador.CoordinarActualizacionTipologiaAsync(solicitud, idDocumento, cancelacion).ConfigureAwait(false);
            if (resultado.IdDocumento != idDocumento || resultado.IdRegistroProduccionDocumental <= 0 || resultado.Contexto != solicitud.Contexto)
                throw new InvalidOperationException("TIPDOC_RESULT_IDENTITY_INVALID");
            var datos = _mapeador.Map<ActualizarTipologiaDocumentalResponseDto>(resultado);
            var respuesta = new AppResponses<ActualizarTipologiaDocumentalResponseDto>
            {
                success = true, message = "OK", data = datos, errors = [],
                meta = new AppMeta { Total = 1, Status = "ok", RequestId = requestId, ResponseVersion = "1.0" }
            };
            if (resultado.IncidenciaResuelta is not null || resultado.FallosSecundarios.Count != 0)
                respuesta.meta.Metadata = new() { ["ResolutionStatus"] = "verified", ["SecondaryFailureCount"] = resultado.FallosSecundarios.Count };
            try
            {
                _logger.LogInformation("tipologias.actualizacion requestId={RequestId} stage={Stage} operation={Operation} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId} cambioAplicado={CambioAplicado}",
                    requestId, "persistence", "ActualizarTipologiaWorkflowRadicacion", "ok", reloj.ElapsedMilliseconds, usuarioId, resultado.CambioAplicado);
            }
            catch (Exception) { respuesta.meta.Metadata ??= new(); respuesta.meta.Metadata["LoggingStatus"] = "unavailable"; }
            return new(200, respuesta);
        }
        catch (Exception causa)
        {
            var codigo = causa is FalloActualizacionTipologiaException fallo ? fallo.Codigo : "TIPDOC-UPD-UNEXPECTED";
            var error = _errores.CrearRespuestaError(codigo, requestId, "endpoint", "ActualizarTipologiaWorkflowRadicacion",
                reloj.ElapsedMilliseconds, usuarioId, causa);
            return new(error.EstadoHttp, error.Respuesta);
        }
    }
}
