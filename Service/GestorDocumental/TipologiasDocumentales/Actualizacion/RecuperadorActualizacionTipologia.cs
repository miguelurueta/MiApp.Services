using System.Collections.Concurrent;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Recupera exclusivamente operaciones propias acreditadas nuevamente contra SQL y configuración del servidor.</summary>
public interface IRecuperadorActualizacionTipologia
{
    /// <summary>Resuelve pendientes del documento o de sus XML compartidos antes de iniciar otra mutación.</summary>
    /// <param name="preparacion">Documento y recursos obtenidos desde una lectura autorizada del servidor.</param>
    /// <param name="cancelacion">Cancelación del trabajo aún no iniciado.</param>
    /// <returns>Tarea completada si no queda una operación incompatible sin resolver.</returns>
    Task RecuperarAntesDeOperacionAsync(PreparacionTransaccionalTipologia preparacion, CancellationToken cancelacion);

    /// <summary>Procesa ubicaciones configuradas al arrancar y durante el mantenimiento del módulo propio.</summary>
    /// <param name="cancelacion">Cancelación operativa del barrido; no se declara completo si se interrumpe.</param>
    /// <returns>Conteos y causas privadas; un pendiente no se transforma en rollback supuesto.</returns>
    Task<ResultadoBarridoRecuperacionTipologia> RecuperarUbicacionesConfiguradasAsync(CancellationToken cancelacion);
}

/// <summary>No actualiza SQL ni usa compensadores; espera la transacción previa y completa/restaura únicamente XML conocidos.</summary>
public sealed class RecuperadorActualizacionTipologia : IRecuperadorActualizacionTipologia
{
    private readonly IUbicacionesRecuperacionTipologiaRepository _ubicaciones;
    private readonly IExploradorManifiestosTipologia _explorador;
    private readonly IRegistroDurableXmlTipologia _registro;
    private readonly IUnidadSqlActualizacionTipologia _sql;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _barridos = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Recibe autoridad SQL, configuración y soporte propio sin depender de almacenamiento.</summary>
    /// <param name="ubicaciones">Ubicaciones/aliases obtenidos de configuración del servidor.</param>
    /// <param name="explorador">Descubrimiento incremental de journals no acreditados todavía.</param>
    /// <param name="registro">Exclusión física y material operativo propio.</param>
    /// <param name="sql">Comprobaciones nuevas que mantienen bloqueos de documento/inventario.</param>
    public RecuperadorActualizacionTipologia(IUbicacionesRecuperacionTipologiaRepository ubicaciones,
        IExploradorManifiestosTipologia explorador, IRegistroDurableXmlTipologia registro, IUnidadSqlActualizacionTipologia sql)
    { _ubicaciones = ubicaciones; _explorador = explorador; _registro = registro; _sql = sql; }

    /// <summary>Incluye el documento aunque ya no tenga expediente; ausencia legítima sin pendientes no bloquea.</summary>
    /// <param name="preparacion">Contexto autorizado previo a adquirir los archivos definitivos.</param>
    /// <param name="cancelacion">Cancelación de la petición antes de mutar.</param>
    /// <returns>Tarea completada solo si los recursos no conservan pendientes incompatibles.</returns>
    public async Task RecuperarAntesDeOperacionAsync(PreparacionTransaccionalTipologia preparacion, CancellationToken cancelacion)
    {
        var resultado = await BarrerAliasConfiguradoAsync(preparacion.Actor.AliasDocumental, preparacion, cancelacion).ConfigureAwait(false);
        if (resultado.Pendientes != 0) throw CrearFalloRecuperacion(resultado.FallosPrivados.FirstOrDefault(), resultado.FallosPrivados.Skip(1).ToArray());
    }

    /// <summary>Recorre aliases configurados de forma independiente y conserva fallos sin publicar rutas ni datos documentales.</summary>
    /// <param name="cancelacion">Cancelación operativa; interrumpir no acredita que acabó el barrido.</param>
    /// <returns>Conteos completos de lo procesado y causas privadas de pendientes.</returns>
    public async Task<ResultadoBarridoRecuperacionTipologia> RecuperarUbicacionesConfiguradasAsync(CancellationToken cancelacion)
    {
        var revisadas = 0; var recuperadas = 0; var pendientes = 0;
        var fallos = new List<Exception>();
        foreach (var alias in _ubicaciones.ConsultarAliasesConfigurados())
        {
            cancelacion.ThrowIfCancellationRequested();
            var resultado = await BarrerAliasConfiguradoAsync(alias, null, cancelacion).ConfigureAwait(false);
            revisadas += resultado.Revisadas; recuperadas += resultado.Recuperadas; pendientes += resultado.Pendientes;
            fallos.AddRange(resultado.FallosPrivados);
        }
        return new() { Revisadas = revisadas, Recuperadas = recuperadas, Pendientes = pendientes, FallosPrivados = fallos };
    }

    /// <summary>Serializa barridos del mismo proceso; los archivos y las filas SQL siguen siendo la exclusión entre instancias.</summary>
    /// <param name="alias">Alias conocido desde configuración o principal autorizado.</param>
    /// <param name="filtro">Documento/recursos de la petición o null para mantenimiento completo.</param>
    /// <param name="cancelacion">Cancelación del recorrido.</param>
    /// <returns>Conteos y pendientes conservados; no oculta errores de lectura como ausencia.</returns>
    private async Task<ResultadoBarridoRecuperacionTipologia> BarrerAliasConfiguradoAsync(string alias,
        PreparacionTransaccionalTipologia? filtro, CancellationToken cancelacion)
    {
        var barrido = _barridos.GetOrAdd(alias, _ => new SemaphoreSlim(1, 1));
        await barrido.WaitAsync(cancelacion).ConfigureAwait(false);
        var revisadas = 0; var recuperadas = 0;
        var fallos = new List<Exception>();
        var vistas = new HashSet<Guid>();
        try
        {
            foreach (var ubicacion in await _ubicaciones.ConsultarUbicacionesConfiguradasAsync(alias, cancelacion).ConfigureAwait(false))
            await foreach (var candidato in _explorador.ExplorarManifiestosPendientesAsync(ubicacion, cancelacion).ConfigureAwait(false))
            {
                if (!string.Equals(candidato.Manifiesto.Identidad.AliasDocumental, alias, StringComparison.OrdinalIgnoreCase)) continue;
                if (filtro is not null && !AfectaRecursosSolicitados(candidato.Manifiesto, filtro)) continue;
                if (!vistas.Add(candidato.Manifiesto.Identidad.IdOperacion)) continue;
                revisadas++;
                try
                {
                    await RecuperarCandidatoAcreditadoAsync(alias, candidato, cancelacion).ConfigureAwait(false);
                    recuperadas++;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception causa) { fallos.Add(causa); }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception causa) { fallos.Add(causa); }
        finally { barrido.Release(); }
        return new() { Revisadas = revisadas, Recuperadas = recuperadas, Pendientes = fallos.Count, FallosPrivados = fallos };
    }

    /// <summary>Usa solo recursos canónicos de SQL, relee el journal bajo exclusión y conserva los bloqueos hasta terminar archivos.</summary>
    /// <param name="alias">Alias configurado que contiene el candidato.</param>
    /// <param name="candidato">Referencia descubierta; ninguna ruta de su contenido se acepta directamente.</param>
    /// <param name="cancelacion">Cancelación previa a resolver la operación.</param>
    /// <returns>Tarea completada con cierre acreditado; cualquier duda conserva material.</returns>
    private async Task RecuperarCandidatoAcreditadoAsync(string alias, CandidatoRecuperacionTipologia candidato, CancellationToken cancelacion)
    {
        var recursos = await _sql.ResolverRecursosRecuperacionAsync(alias, candidato.Manifiesto, cancelacion).ConfigureAwait(false);
        var nombre = candidato.Manifiesto.Identidad.IdOperacion.ToString("N") + ".json";
        if (!recursos.Where(x => x.AplicaXml).Any(x => SesionRegistroDurableTipologia.ComparadorRutas.Equals(
                Path.GetFullPath(candidato.RutaManifiesto), Path.Combine(SesionRegistroDurableTipologia.ObtenerDirectorioRecurso(x.RutaXml!), nombre))))
            throw CrearFalloRecuperacion();
        ISesionRegistroDurableTipologia? archivos = null;
        IResultadoSqlActualizacionTipologia? resultadoSql = null;
        Exception? principal = null;
        var secundarios = new List<Exception>();
        try
        {
            archivos = await _registro.AbrirRecursosXmlAsync(recursos, cancelacion).ConfigureAwait(false);
            var actuales = archivos.ConsultarOperacionesPendientes();
            var actual = actuales.SingleOrDefault(x => x.Identidad.IdOperacion == candidato.Manifiesto.Identidad.IdOperacion);
            if (actual is null)
            {
                if (actuales.Count != 0) throw CrearFalloRecuperacion();
            }
            else
            {
            resultadoSql = await _sql.AcreditarRecuperacionSqlAsync(alias, actual, cancelacion).ConfigureAwait(false);
            if (resultadoSql.Estado == EstadoConfirmacionSqlTipologia.Indeterminada) throw CrearFalloRecuperacion();
            cancelacion.ThrowIfCancellationRequested();
            archivos.ReconciliarRepresentacionesXml(actual.Identidad.IdOperacion, resultadoSql.Estado);
            archivos.FinalizarOperacionXml(actual.Identidad.IdOperacion, resultadoSql.Estado);
            }
        }
        catch (Exception causa) { principal = causa; }
        finally
        {
            if (resultadoSql is not null) secundarios.AddRange(resultadoSql.CerrarConexionesSql());
            try { archivos?.Dispose(); }
            catch (Exception causa) { secundarios.Add(causa); }
        }
        if (principal is not null || secundarios.Count != 0) throw CrearFalloRecuperacion(principal, secundarios);
    }

    /// <summary>Selecciona pendientes por identidad documental o XML compartido sin admitir rutas libres de la petición.</summary>
    /// <param name="manifiesto">Candidato de una ubicación del servidor.</param>
    /// <param name="solicitada">Identidad/recursos obtenidos desde SQL y autorización.</param>
    /// <returns>True cuando el pendiente podría ser incompatible con la operación solicitada.</returns>
    private static bool AfectaRecursosSolicitados(ManifiestoRecuperacionTipologia manifiesto, PreparacionTransaccionalTipologia solicitada) =>
        (manifiesto.Identidad.IdDocumento == solicitada.Plan.Anterior.IdDocumento &&
            string.Equals(manifiesto.Identidad.NombreGabinete, solicitada.Plan.Anterior.NombreGabinete, StringComparison.OrdinalIgnoreCase)) ||
        manifiesto.Archivos.Any(x => solicitada.Expedientes.Any(y => y.AplicaXml && SesionRegistroDurableTipologia.ComparadorRutas.Equals(x.RutaXml, y.RutaXml)));

    /// <summary>Conserva causa principal y secundarios privados con un diagnóstico público controlado.</summary>
    /// <param name="principal">Causa original disponible.</param>
    /// <param name="secundarios">Fallos de cierre o del resto del barrido.</param>
    /// <returns>Fallo estable que conserva el pendiente sin exponer datos operativos.</returns>
    private static FalloActualizacionTipologiaException CrearFalloRecuperacion(Exception? principal = null, IReadOnlyList<Exception>? secundarios = null) =>
        new("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "RecuperarActualizacionTipologia", principal,
            fallosSecundarios: secundarios);
}
