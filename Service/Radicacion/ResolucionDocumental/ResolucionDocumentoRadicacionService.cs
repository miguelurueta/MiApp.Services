using System.Data;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.PlantillaRadicado;
using MiApp.Models.Models.Radicacion.ResolucionDocumental;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.Radicador.PlantillaRadicado;
using MiApp.Repository.Repositorio.Radicador.ResolucionDocumental;
using MiApp.Services.Service.Radicacion.PlantillaRadicado.Errors;
using MiApp.Services.Service.Radicacion.ResolucionDocumental.Errors;

namespace MiApp.Services.Service.Radicacion.ResolucionDocumental;

/// <summary>Capacidad interna compartida para configuración, documentos históricos y selección operativa.</summary>
public interface IResolucionDocumentoRadicacionService
{
    /// <summary>Resuelve tabla por ID explícito, conservando configuración histórica y contexto backend.</summary>
    /// <param name="idPlantilla">ID positivo de la plantilla seleccionada.</param>
    /// <param name="aliasDa">Alias DA ya obtenido del contexto autenticado.</param>
    /// <param name="usuarioId">Actor autenticado para correlación, sin introducir propiedad por registro.</param>
    /// <param name="requestId">Correlación del contexto HTTP o del caso de uso.</param>
    /// <param name="conexion">Conexión del llamador o nula para lectura propia.</param>
    /// <param name="transaccion">Transacción de esa conexión, sin cambios de propiedad.</param>
    /// <param name="bloquear">Revalidación bloqueante que exige transacción.</param>
    /// <param name="cancellationToken">Cancelación observable de las etapas nuevas.</param>
    /// <param name="diagnostico">Captura interna opcional que permite inspeccionar causa/limpieza.</param>
    /// <returns>Configuración contrastada o fallo seguro; cancelación se propaga.</returns>
    Task<AppResponses<PlantillaDocumentalRadicacion?>> ResolverTablaPlantillaRadicacionAsync(int idPlantilla,
        string aliasDa, int usuarioId, string? requestId, IDbConnection? conexion = null, IDbTransaction? transaccion = null,
        bool bloquear = false, CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null);

    /// <summary>Resuelve un documento existente sin sustituir sus identidades por la plantilla operativa.</summary>
    /// <param name="consecutivo">Consecutivo completo que identifica la referencia.</param>
    /// <param name="aliasDa">Alias backend autenticado correspondiente a datos y recursos.</param>
    /// <param name="usuarioId">Actor autenticado del evento seguro.</param>
    /// <param name="requestId">Correlación backend disponible.</param>
    /// <param name="idPlantilla">Plantilla explícita opcional que debe concordar.</param>
    /// <param name="idDocumento">Documento explícito opcional que debe concordar.</param>
    /// <param name="conexion">Recurso del llamador o nulo para lectura propia.</param>
    /// <param name="transaccion">Transacción de ese recurso, si corresponde.</param>
    /// <param name="bloquear">Solicita bloqueo únicamente bajo transacción.</param>
    /// <param name="cancellationToken">Cancelación entre consultas y en Dapper cancelable.</param>
    /// <param name="diagnostico">Captura opcional de causas y secundarios internos.</param>
    /// <returns>Identidad real o motivo proyectado sin datos sensibles.</returns>
    Task<AppResponses<IdentidadDocumentalRadicacion?>> ResolverIdentidadDocumentoRadicacionAsync(string consecutivo,
        string aliasDa, int usuarioId, string? requestId, int? idPlantilla = null, long? idDocumento = null,
        IDbConnection? conexion = null, IDbTransaction? transaccion = null, bool bloquear = false,
        CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null);

    /// <summary>Delega selección operativa por dirección y revalida identidad esperada dentro de recursos aportados.</summary>
    /// <param name="aliasDa">Alias backend autenticado.</param>
    /// <param name="direccion">Dirección interna acreditada por el caso de uso.</param>
    /// <param name="usuarioId">Actor autenticado del evento correlacionado.</param>
    /// <param name="requestId">Correlación backend.</param>
    /// <param name="idPlantillaEsperada">ID requerido para revalidar dentro de transacción.</param>
    /// <param name="conexion">Conexión del llamador, emparejada con transacción e ID esperado.</param>
    /// <param name="transaccion">Transacción del llamador que conserva su propiedad.</param>
    /// <param name="cancellationToken">Comprobación antes/después del selector heredado sin token.</param>
    /// <param name="diagnostico">Captura opcional de la causa del selector.</param>
    /// <returns>Resultado del selector de SCRUM-496 con contrato funcional preservado y correlación segura.</returns>
    Task<AppResponses<SystemPlantillaRadicado?>> ResolverPlantillaOperativaRadicacionAsync(string aliasDa,
        DireccionPlantillaRadicacion direccion, int usuarioId, string? requestId, int? idPlantillaEsperada = null,
        IDbConnection? conexion = null, IDbTransaction? transaccion = null,
        CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null);
}

/// <summary>Orquesta lecturas independientes y reutiliza el selector operativo sin crear rutas públicas.</summary>
public sealed class ResolucionDocumentoRadicacionService : IResolucionDocumentoRadicacionService
{
    private readonly IResolucionDocumentoRadicacionRepository _repositorio;
    private readonly ISystemPlantillaRadicadoR _selector;
    private readonly ILogger<ResolucionDocumentoRadicacionService> _logger;

    /// <summary>Compone resolución, selección existente y logging seguro sin depender del controller o del alta.</summary>
    /// <param name="repositorio">Capacidad de lectura documental por alias y recursos.</param>
    /// <param name="selector">Selector único entregado por SCRUM-496.</param>
    /// <param name="logger">Destino de eventos estructurados, sin excepciones crudas.</param>
    public ResolucionDocumentoRadicacionService(IResolucionDocumentoRadicacionRepository repositorio,
        ISystemPlantillaRadicadoR selector, ILogger<ResolucionDocumentoRadicacionService> logger)
    {
        _repositorio = repositorio;
        _selector = selector;
        _logger = logger;
    }

    /// <summary>Resuelve tabla por ID explícito, conservando configuración histórica y contexto backend.</summary>
    /// <param name="idPlantilla">ID positivo de la plantilla seleccionada.</param>
    /// <param name="aliasDa">Alias DA ya obtenido del contexto autenticado.</param>
    /// <param name="usuarioId">Actor autenticado para correlación, sin introducir propiedad por registro.</param>
    /// <param name="requestId">Correlación del contexto HTTP o del caso de uso.</param>
    /// <param name="conexion">Conexión del llamador o nula para lectura propia.</param>
    /// <param name="transaccion">Transacción de esa conexión, sin cambios de propiedad.</param>
    /// <param name="bloquear">Revalidación bloqueante que exige transacción.</param>
    /// <param name="cancellationToken">Cancelación observable de las etapas nuevas.</param>
    /// <param name="diagnostico">Captura interna opcional que permite inspeccionar causa/limpieza.</param>
    /// <returns>Configuración contrastada o fallo seguro; cancelación se propaga.</returns>
    public Task<AppResponses<PlantillaDocumentalRadicacion?>> ResolverTablaPlantillaRadicacionAsync(int idPlantilla,
        string aliasDa, int usuarioId, string? requestId, IDbConnection? conexion = null, IDbTransaction? transaccion = null,
        bool bloquear = false, CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null)
        => EjecutarResolucionDocumentalAsync(aliasDa, usuarioId, requestId, "resolve-document-table", diagnostico,
            captura => _repositorio.ConsultarTablaPlantillaRadicacionAsync(idPlantilla, aliasDa, captura, conexion, transaccion, bloquear, cancellationToken), cancellationToken);

    /// <summary>Resuelve un documento existente sin sustituir sus identidades por la plantilla operativa.</summary>
    /// <param name="consecutivo">Consecutivo completo que identifica la referencia.</param>
    /// <param name="aliasDa">Alias backend autenticado correspondiente a datos y recursos.</param>
    /// <param name="usuarioId">Actor autenticado del evento seguro.</param>
    /// <param name="requestId">Correlación backend disponible.</param>
    /// <param name="idPlantilla">Plantilla explícita opcional que debe concordar.</param>
    /// <param name="idDocumento">Documento explícito opcional que debe concordar.</param>
    /// <param name="conexion">Recurso del llamador o nulo para lectura propia.</param>
    /// <param name="transaccion">Transacción de ese recurso, si corresponde.</param>
    /// <param name="bloquear">Solicita bloqueo únicamente bajo transacción.</param>
    /// <param name="cancellationToken">Cancelación entre consultas y en Dapper cancelable.</param>
    /// <param name="diagnostico">Captura opcional de causas y secundarios internos.</param>
    /// <returns>Identidad real o motivo proyectado sin datos sensibles.</returns>
    public Task<AppResponses<IdentidadDocumentalRadicacion?>> ResolverIdentidadDocumentoRadicacionAsync(string consecutivo,
        string aliasDa, int usuarioId, string? requestId, int? idPlantilla = null, long? idDocumento = null,
        IDbConnection? conexion = null, IDbTransaction? transaccion = null, bool bloquear = false,
        CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null)
        => EjecutarResolucionDocumentalAsync(aliasDa, usuarioId, requestId, "resolve-document-identity", diagnostico,
            captura => _repositorio.ConsultarIdentidadDocumentoRadicacionAsync(consecutivo, aliasDa, captura, idPlantilla,
                idDocumento, conexion, transaccion, bloquear, cancellationToken), cancellationToken);

    /// <summary>Delega selección operativa por dirección y revalida identidad esperada dentro de recursos aportados.</summary>
    /// <param name="aliasDa">Alias backend autenticado.</param>
    /// <param name="direccion">Dirección interna acreditada por el caso de uso.</param>
    /// <param name="usuarioId">Actor autenticado del evento correlacionado.</param>
    /// <param name="requestId">Correlación backend.</param>
    /// <param name="idPlantillaEsperada">ID requerido para revalidar dentro de transacción.</param>
    /// <param name="conexion">Conexión del llamador, emparejada con transacción e ID esperado.</param>
    /// <param name="transaccion">Transacción del llamador que conserva su propiedad.</param>
    /// <param name="cancellationToken">Comprobación antes/después del selector heredado sin token.</param>
    /// <param name="diagnostico">Captura opcional de la causa del selector.</param>
    /// <returns>Resultado del selector de SCRUM-496 con contrato funcional preservado y correlación segura.</returns>
    public async Task<AppResponses<SystemPlantillaRadicado?>> ResolverPlantillaOperativaRadicacionAsync(string aliasDa,
        DireccionPlantillaRadicacion direccion, int usuarioId, string? requestId, int? idPlantillaEsperada = null,
        IDbConnection? conexion = null, IDbTransaction? transaccion = null,
        CancellationToken cancellationToken = default, DatabaseOperationDiagnostics? diagnostico = null)
    {
        var reloj = Stopwatch.StartNew();
        var captura = diagnostico ?? new DatabaseOperationDiagnostics();
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        const string operacion = "resolve-operation-template";
        AppResponses<SystemPlantillaRadicado?> respuesta;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(aliasDa) || usuarioId <= 0 ||
                (conexion is not null || transaccion is not null || idPlantillaEsperada.HasValue) &&
                (conexion?.State != ConnectionState.Open || transaccion?.Connection is null ||
                 !ReferenceEquals(transaccion.Connection, conexion) || idPlantillaEsperada is not > 0))
                respuesta = ErroresResolucionDocumental.CrearFalloResolucionDocumental<SystemPlantillaRadicado>(MotivoResolucionDocumental.ContextoInvalido, correlacion, operacion, captura);
            else if (conexion is not null && !_repositorio.ValidarConexionContextoDocumental(aliasDa, conexion))
                respuesta = ErroresResolucionDocumental.CrearFalloResolucionDocumental<SystemPlantillaRadicado>(MotivoResolucionDocumental.ContextoInvalido, correlacion, operacion, captura);
            else
            {
                var origen = idPlantillaEsperada.HasValue
                    ? await _selector.RevalidarPlantillaPredeterminadaPorDireccionAsync(aliasDa, direccion, idPlantillaEsperada.Value, conexion!, transaccion!, captura)
                    : await ErroresSeleccionPlantilla.ConsultarPlantillaConDiagnosticoAsync(_selector, aliasDa, direccion, captura);
                cancellationToken.ThrowIfCancellationRequested();
                respuesta = origen is { success: true, data: not null }
                    ? CrearExitoResolucionDocumental<SystemPlantillaRadicado>(origen.data, correlacion)
                    : ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<SystemPlantillaRadicado?>(origen, correlacion,
                        mensajePublico: "No se pudo encontrar la plantilla de radicación por defecto. Por favor, contacte a su administrador.");
                respuesta.meta!.RequestId = correlacion;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception causa)
        {
            captura.Capture(operacion, causa);
            respuesta = ErroresSeleccionPlantilla.PropagarFalloSeleccionPlantilla<SystemPlantillaRadicado?>(null, correlacion,
                mensajePublico: "No se pudo encontrar la plantilla de radicación por defecto. Por favor, contacte a su administrador.");
            respuesta.meta!.RequestId = correlacion;
        }
        if (!respuesta.success && captura.Cause is not null &&
            respuesta.meta?.Metadata?.GetValueOrDefault("TechnicalCode") as string == "PLANTILLA_CONSULTA_SIN_CAUSA_TECNICA")
        {
            var tecnica = ErroresResolucionDocumental.CrearFalloResolucionDocumental<SystemPlantillaRadicado>(
                MotivoResolucionDocumental.FalloConsulta, correlacion, operacion, captura);
            respuesta.meta.Metadata["TechnicalCode"] = tecnica.meta!.Metadata!["TechnicalCode"];
            respuesta.meta.Metadata["TechnicalDetail"] = tecnica.meta.Metadata["TechnicalDetail"];
        }
        RegistrarResultadoDocumental(respuesta, usuarioId, reloj.ElapsedMilliseconds, operacion, captura);
        return respuesta;
    }

    /// <summary>Conserva resultados y causas de una operación nueva, separando errores de contexto y proveedor.</summary>
    /// <typeparam name="T">Dato interno esperado.</typeparam>
    /// <param name="aliasDa">Contexto backend autenticado.</param>
    /// <param name="usuarioId">Actor positivo, sin filtro de propietario documental.</param>
    /// <param name="requestId">Correlación disponible.</param>
    /// <param name="operacion">Nombre interno constante de la operación.</param>
    /// <param name="diagnostico">Captura opcional propiedad del llamador.</param>
    /// <param name="consultar">Lectura que retorna un motivo tipado.</param>
    /// <param name="cancellationToken">Cancelación observable, propagada sin convertirla en fallo técnico.</param>
    /// <returns>Resultado seguro con datos o causa proyectada; logging no reemplaza el resultado.</returns>
    private async Task<AppResponses<T?>> EjecutarResolucionDocumentalAsync<T>(string aliasDa, int usuarioId,
        string? requestId, string operacion, DatabaseOperationDiagnostics? diagnostico,
        Func<DatabaseOperationDiagnostics, Task<ResultadoResolucionDocumental<T>>> consultar,
        CancellationToken cancellationToken) where T : class
    {
        var reloj = Stopwatch.StartNew();
        var captura = diagnostico ?? new DatabaseOperationDiagnostics();
        var correlacion = ErroresResolucionDocumental.NormalizarCorrelacionDocumental(requestId);
        AppResponses<T?> respuesta;
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(aliasDa) || usuarioId <= 0)
                respuesta = ErroresResolucionDocumental.CrearFalloResolucionDocumental<T>(MotivoResolucionDocumental.ContextoInvalido, correlacion, operacion, captura);
            else
            {
                var resultado = await consultar(captura);
                cancellationToken.ThrowIfCancellationRequested();
                if (resultado is { EsCorrecto: true })
                    respuesta = CrearExitoResolucionDocumental(resultado.Valor!, correlacion);
                else
                {
                    var motivo = resultado?.Motivo is null or MotivoResolucionDocumental.Ninguno
                        ? MotivoResolucionDocumental.FalloConsulta : resultado.Motivo;
                    if (motivo == MotivoResolucionDocumental.FalloConsulta && !captura.Failed) captura.Capture(operacion, null);
                    respuesta = ErroresResolucionDocumental.CrearFalloResolucionDocumental<T>(motivo, correlacion, operacion, captura);
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception causa)
        {
            captura.Capture(operacion, causa);
            respuesta = ErroresResolucionDocumental.CrearFalloResolucionDocumental<T>(MotivoResolucionDocumental.FalloConsulta, correlacion, operacion, captura);
        }
        RegistrarResultadoDocumental(respuesta, usuarioId, reloj.ElapsedMilliseconds, operacion, captura);
        return respuesta;
    }

    /// <summary>Construye éxito sin incluir alias, excepciones o recursos del backend.</summary>
    /// <typeparam name="T">Dato interno contrastado.</typeparam>
    /// <param name="valor">Dato no nulo de la operación.</param>
    /// <param name="correlacion">Correlación normalizada compartida con logs.</param>
    /// <returns>Envelope interno exitoso y sin errores.</returns>
    private static AppResponses<T?> CrearExitoResolucionDocumental<T>(T valor, string correlacion) where T : class
        => new() { success = true, message = "OK", data = valor, errors = [], meta = new AppMeta { Status = "success", RequestId = correlacion } };

    /// <summary>Emite campos seguros y mantiene un fallo del logger como secundario sin reemplazar la respuesta.</summary>
    /// <typeparam name="T">Datos de la respuesta; no se registran.</typeparam>
    /// <param name="respuesta">Resultado cuya metadata controlada se usa para correlación.</param>
    /// <param name="usuarioId">Actor autenticado pertinente, si es positivo.</param>
    /// <param name="duracionMs">Tiempo observado de la operación.</param>
    /// <param name="operacion">Operación interna constante.</param>
    /// <param name="diagnostico">Destino interno del fallo secundario de logging.</param>
    private void RegistrarResultadoDocumental<T>(AppResponses<T?> respuesta, int usuarioId, long duracionMs,
        string operacion, DatabaseOperationDiagnostics diagnostico) where T : class
    {
        try
        {
            _logger.LogInformation("Resolucion documental RequestId={RequestId} Stage={Stage} Operation={Operation} ErrorCode={ErrorCode} MetaStatus={MetaStatus} DurationMs={DurationMs} UsuarioId={UsuarioId}",
                respuesta.meta?.RequestId, respuesta.meta?.Metadata?.GetValueOrDefault("Stage") ?? "lookup",
                respuesta.meta?.Metadata?.GetValueOrDefault("Operation") ?? operacion,
                respuesta.errors?.OfType<MiApp.DTOs.DTOs.Errors.AppError>().FirstOrDefault()?.Code,
                respuesta.meta?.Status, duracionMs, usuarioId > 0 ? usuarioId : null);
        }
        catch (Exception secundaria)
        {
            if (!respuesta.success && !diagnostico.Failed) diagnostico.Capture(operacion, null);
            diagnostico.CaptureSecondary("log-document-resolution", secundaria);
        }
    }
}
