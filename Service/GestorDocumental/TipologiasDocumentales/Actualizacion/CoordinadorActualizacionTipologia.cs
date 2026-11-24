using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Coordina la transacción y los archivos propios sin usar compensadores de almacenamiento.</summary>
public interface ICoordinadorActualizacionTipologia
{
    /// <summary>Acredita todos los controles, conserva exclusión propia y responde solo con persistencia comprobada.</summary>
    /// <param name="solicitud">Contrato WF/RA validado; ninguna ruta ni clasificación proviene del cliente.</param>
    /// <param name="idDocumento">Documento dentro del gabinete/contexto acreditados.</param>
    /// <param name="cancelacion">Cancelación de petición; no interrumpe la resolución de efectos ya iniciados.</param>
    /// <returns>Valores comprobados y cambio real; un resultado incierto conserva material y devuelve fallo tipado.</returns>
    Task<ResultadoCoordinacionTipologia> CoordinarActualizacionTipologiaAsync(
        ActualizarTipologiaWorkflowRadicacionRequestDto solicitud, long idDocumento, CancellationToken cancelacion);
}

/// <summary>Conserva el orden preparación, SQL/auditoría, XML, commit y comprobación independiente.</summary>
public sealed class CoordinadorActualizacionTipologia : ICoordinadorActualizacionTipologia
{
    private readonly IUnidadSqlActualizacionTipologia _unidadSql;
    private readonly IRegistroDurableXmlTipologia _registroXml;
    private readonly IRecuperadorActualizacionTipologia? _recuperador;

    /// <summary>Recibe los dos soportes propios; almacenamiento permanece fuera de este recorrido.</summary>
    /// <param name="unidadSql">Trabajo transaccional y comprobación nueva con bloqueos retenidos.</param>
    /// <param name="registroXml">Registro y exclusión propios para los XML aplicables.</param>
    /// <param name="recuperador">Recuperación previa propia; la DI final del módulo la proporcionará.</param>
    public CoordinadorActualizacionTipologia(IUnidadSqlActualizacionTipologia unidadSql, IRegistroDurableXmlTipologia registroXml,
        IRecuperadorActualizacionTipologia? recuperador = null)
    { _unidadSql = unidadSql; _registroXml = registroXml; _recuperador = recuperador; }

    /// <summary>Libera la lectura preliminar antes de adquirir archivos y revalida el conjunto bajo los bloqueos definitivos.</summary>
    /// <param name="solicitud">Petición normalizada del contrato nuevo.</param>
    /// <param name="idDocumento">Documento solicitado.</param>
    /// <param name="cancelacion">Cancelación anterior a la decisión de commit.</param>
    /// <returns>Resultado acreditado, incluso cuando se resolvió un commit cuya respuesta se perdió.</returns>
    public async Task<ResultadoCoordinacionTipologia> CoordinarActualizacionTipologiaAsync(
        ActualizarTipologiaWorkflowRadicacionRequestDto solicitud, long idDocumento, CancellationToken cancelacion)
    {
        var idOperacion = Guid.NewGuid();
        var secundarios = new List<Exception>();
        PreparacionTransaccionalTipologia preliminar;
        var lectura = await _unidadSql.AbrirTrabajoSqlAsync(solicitud, idDocumento, idOperacion, cancelacion).ConfigureAwait(false);
        try { preliminar = lectura.Preparacion; lectura.RevertirCambiosSql(); }
        catch (Exception causa)
        {
            secundarios.AddRange(lectura.CerrarConexionesSql());
            throw CrearFalloCoordinacion(causa, false, secundarios);
        }
        secundarios.AddRange(lectura.CerrarConexionesSql());
        if (secundarios.Count != 0) throw CrearFalloCoordinacion(null, false, secundarios);
        ISesionRegistroDurableTipologia? xml = null;
        ResultadoCoordinacionTipologia? resultado = null;
        Exception? principal = null;
        try
        {
            if (_recuperador is not null) await _recuperador.RecuperarAntesDeOperacionAsync(preliminar, cancelacion).ConfigureAwait(false);
            if (preliminar.Expedientes.Any(x => x.AplicaXml))
            {
                xml = await _registroXml.AbrirRecursosXmlAsync(preliminar.Expedientes, cancelacion).ConfigureAwait(false);
                if (xml.ConsultarOperacionesPendientes().Count != 0)
                    throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "CoordinarActualizacionTipologia");
            }
            resultado = await EjecutarProtocoloBajoBloqueosAsync(solicitud, idDocumento, idOperacion, preliminar,
                xml, secundarios, cancelacion).ConfigureAwait(false);
        }
        catch (Exception causa) { principal = causa; }
        try { xml?.Dispose(); }
        catch (Exception causa) { secundarios.Add(causa); }
        if (principal is not null) throw CrearFalloCoordinacion(principal,
            principal is FalloActualizacionTipologiaException { Codigo: not "TIPDOC-UPD-RECOVERY-PENDING" }, secundarios);
        return resultado! with { FallosSecundarios = secundarios.ToArray() };
    }

    /// <summary>Decide commit solo después del reemplazo y conserva la causa principal mientras intenta resolver efectos.</summary>
    /// <param name="solicitud">Contrato acreditado nuevamente por el trabajo definitivo.</param>
    /// <param name="idDocumento">Documento solicitado.</param>
    /// <param name="idOperacion">Operación compartida entre material y auditorías.</param>
    /// <param name="preliminar">Conjunto identificado antes de adquirir los archivos.</param>
    /// <param name="xml">Sesión exclusiva o null cuando legítimamente no aplica XML.</param>
    /// <param name="secundarios">Fallos privados de resolución que no reemplazan la causa inicial.</param>
    /// <param name="cancelacion">Cancelación previa a commit; la recuperación usa un token independiente.</param>
    /// <returns>Estado comprobado o fallo tipado sin restauración ciega.</returns>
    private async Task<ResultadoCoordinacionTipologia> EjecutarProtocoloBajoBloqueosAsync(
        ActualizarTipologiaWorkflowRadicacionRequestDto solicitud, long idDocumento, Guid idOperacion,
        PreparacionTransaccionalTipologia preliminar, ISesionRegistroDurableTipologia? xml,
        List<Exception> secundarios, CancellationToken cancelacion)
    {
        ITrabajoSqlActualizacionTipologia? trabajo = null;
        PreparacionTransaccionalTipologia? preparacion = null;
        ManifiestoRecuperacionTipologia? manifiesto = null;
        ResultadoEscrituraTipologia? escritura = null;
        var commitSolicitado = false;
        var sqlIntentado = false;
        var xmlIntentado = false;
        Exception principal;
        try
        {
            trabajo = await _unidadSql.AbrirTrabajoSqlAsync(solicitud, idDocumento, idOperacion, cancelacion).ConfigureAwait(false);
            preparacion = trabajo.Preparacion;
            if (preliminar.Actor != preparacion.Actor || preliminar.Contexto != preparacion.Contexto ||
                preliminar.Plan.Anterior.IdDocumento != preparacion.Plan.Anterior.IdDocumento ||
                preliminar.Plan.Anterior.IdRegistroProduccionDocumental != preparacion.Plan.Anterior.IdRegistroProduccionDocumental ||
                !UnidadSqlActualizacionTipologia.CompararAsociacionesSql(preliminar.Expedientes, preparacion.Expedientes, false, string.Empty))
                throw new FalloActualizacionTipologiaException("TIPDOC-UPD-CONCURRENT-CHANGE", "persistence", "CoordinarActualizacionTipologia");
            if (xml is not null)
            {
                xmlIntentado = true;
                manifiesto = xml.PrepararMaterialOperacion(new IdentidadRecuperacionTipologia
                {
                    IdOperacion = idOperacion, AliasDocumental = preparacion.Actor.AliasDocumental,
                    NombreGabinete = preparacion.Plan.Anterior.NombreGabinete, IdDocumento = idDocumento,
                    IdRegistroProduccionDocumental = preparacion.Plan.Anterior.IdRegistroProduccionDocumental,
                    UsuarioId = preparacion.Actor.UsuarioGestionId, Contexto = preparacion.Actor.Contexto
                }, preparacion.Plan.InventarioDestino.DescripcionTipologia, new EstadoSqlRecuperacionTipologia
                { Plan = preparacion.Plan, Radicado = preparacion.Contexto.Radicado, Expedientes = preparacion.Expedientes });
            }
            var cambiaXml = manifiesto?.Archivos.Any(x => x.HashOriginal != x.HashNuevo) == true;
            sqlIntentado = true;
            escritura = await trabajo.AplicarCambiosSqlAsync(cambiaXml, cancelacion).ConfigureAwait(false);
            if (!escritura.CambioAplicado)
            {
                if (escritura.Auditoria is not null || cambiaXml || preparacion.Plan.Anterior.Gabinete != preparacion.Plan.GabineteDestino ||
                    preparacion.Plan.Anterior.Inventario != preparacion.Plan.InventarioDestino || preparacion.Expedientes.Any(x =>
                        x.Indice is not null && x.Indice.TipologiaDocumental != (preparacion.Plan.InventarioDestino.DescripcionTipologia ?? string.Empty)))
                    throw new InvalidOperationException("TIPDOC_NOOP_CONTRADICTORY");
                trabajo.RevertirCambiosSql();
                secundarios.AddRange(trabajo.CerrarConexionesSql());
                trabajo = null;
                await ComprobarYCerrarArchivosAsync(preparacion, null, xml, EstadoConfirmacionSqlTipologia.NoConfirmada, secundarios).ConfigureAwait(false);
                return CrearResultadoComprobado(preparacion, false);
            }
            if (escritura.Auditoria is null) throw new InvalidOperationException("TIPDOC_AUDIT_REQUIRED");
            if (xml is not null)
            {
                xml.GuardarReferenciaAuditoria(idOperacion, escritura.Auditoria);
                xml.AplicarReemplazosPreparados(idOperacion);
            }
            cancelacion.ThrowIfCancellationRequested();
            commitSolicitado = true;
            trabajo.ConfirmarCambiosSql();
            secundarios.AddRange(trabajo.CerrarConexionesSql());
            trabajo = null;
            await ComprobarYCerrarArchivosAsync(preparacion, escritura.Auditoria, xml,
                EstadoConfirmacionSqlTipologia.Confirmada, secundarios).ConfigureAwait(false);
            return CrearResultadoComprobado(preparacion, true);
        }
        catch (Exception causa) { principal = causa; }

        if (trabajo is not null)
        {
            if (!commitSolicitado)
            {
                try { trabajo.RevertirCambiosSql(); }
                catch (Exception causa) { secundarios.Add(causa); }
            }
            secundarios.AddRange(trabajo.CerrarConexionesSql());
        }
        if (preparacion is null || (!sqlIntentado && !xmlIntentado))
            throw CrearFalloCoordinacion(principal, true, secundarios);

        var revertida = false;
        IResultadoSqlActualizacionTipologia? comprobacion = null;
        try
        {
            if (xmlIntentado && manifiesto is null)
                manifiesto = xml!.ConsultarOperacionesPendientes().SingleOrDefault(x => x.Identidad.IdOperacion == idOperacion);
            comprobacion = await _unidadSql.AcreditarResultadoSqlAsync(preparacion, escritura?.Auditoria, CancellationToken.None).ConfigureAwait(false);
            if (comprobacion.Estado == EstadoConfirmacionSqlTipologia.Confirmada && commitSolicitado && escritura?.CambioAplicado == true)
            {
                xml?.ReconciliarRepresentacionesXml(idOperacion, comprobacion.Estado);
                xml?.FinalizarOperacionXml(idOperacion, comprobacion.Estado);
                return CrearResultadoComprobado(preparacion, true) with { IncidenciaResuelta = principal };
            }
            if (comprobacion.Estado == EstadoConfirmacionSqlTipologia.NoConfirmada)
            {
                if (manifiesto is not null)
                {
                    xml!.ReconciliarRepresentacionesXml(idOperacion, comprobacion.Estado);
                    xml.FinalizarOperacionXml(idOperacion, comprobacion.Estado);
                }
                revertida = true;
            }
        }
        catch (Exception causa) { secundarios.Add(causa); }
        finally { if (comprobacion is not null) secundarios.AddRange(comprobacion.CerrarConexionesSql()); }
        throw CrearFalloCoordinacion(principal, revertida, secundarios);
    }

    /// <summary>Conserva los bloqueos de la conexión nueva hasta comprobar/reconciliar/cerrar todos los XML.</summary>
    /// <param name="preparacion">Estado servidor anterior/destino.</param>
    /// <param name="auditoria">Referencia exacta o null en el no-op.</param>
    /// <param name="xml">Sesión retenida o null sin XML.</param>
    /// <param name="esperado">Resultado SQL que debe quedar acreditado.</param>
    /// <param name="secundarios">Fallos privados de cierre.</param>
    /// <returns>Tarea completada únicamente con resultado y archivos coherentes.</returns>
    private async Task ComprobarYCerrarArchivosAsync(PreparacionTransaccionalTipologia preparacion,
        ReferenciaAuditoriaTipologia? auditoria, ISesionRegistroDurableTipologia? xml,
        EstadoConfirmacionSqlTipologia esperado, List<Exception> secundarios)
    {
        var comprobacion = await _unidadSql.AcreditarResultadoSqlAsync(preparacion, auditoria, CancellationToken.None).ConfigureAwait(false);
        try
        {
            if (comprobacion.Estado != esperado) throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING",
                "recovery", "AcreditarResultadoSqlTipologia");
            if (esperado == EstadoConfirmacionSqlTipologia.Confirmada) xml?.ReconciliarRepresentacionesXml(preparacion.Auditoria.IdOperacion, esperado);
            xml?.FinalizarOperacionXml(preparacion.Auditoria.IdOperacion, esperado);
        }
        finally { secundarios.AddRange(comprobacion.CerrarConexionesSql()); }
    }

    /// <summary>Proyecta únicamente valores cuya persistencia se acreditó; excluye material operativo del resultado público.</summary>
    /// <param name="preparacion">Estado acreditado del caso de uso.</param>
    /// <param name="cambio">Cambio real, con auditoría cuando es true.</param>
    /// <returns>Resultado interno para el mapping HTTP posterior.</returns>
    private static ResultadoCoordinacionTipologia CrearResultadoComprobado(PreparacionTransaccionalTipologia preparacion, bool cambio) => new()
    {
        Contexto = preparacion.Contexto.Contexto,
        IdDocumento = preparacion.Plan.Anterior.IdDocumento,
        IdRegistroProduccionDocumental = preparacion.Plan.Anterior.IdRegistroProduccionDocumental,
        NombreGabinete = preparacion.Plan.Anterior.NombreGabinete,
        Clasificacion = preparacion.Plan.InventarioDestino, CambioAplicado = cambio
    };

    /// <summary>Distingue reversión comprobada de resultado pendiente y conserva por separado cada causa secundaria.</summary>
    /// <param name="principal">Causa inicial conservada en memoria.</param>
    /// <param name="revertida">True solo sin efectos iniciados o con estado anterior y restauración comprobados.</param>
    /// <param name="secundarios">Causas privadas de rollback, cierre o restauración.</param>
    /// <returns>Fallo controlado sin rutas ni texto crudo del proveedor.</returns>
    private static FalloActualizacionTipologiaException CrearFalloCoordinacion(Exception? principal, bool revertida, IReadOnlyList<Exception> secundarios)
    {
        var codigo = !revertida ? "TIPDOC-UPD-RECOVERY-PENDING" : principal switch
        {
            FalloActualizacionTipologiaException fallo when fallo.Codigo != "TIPDOC-UPD-RECOVERY-PENDING" => fallo.Codigo,
            RepresentacionTipologiaInvalidaException => "TIPDOC-UPD-RELATION-INCONSISTENT",
            _ => "TIPDOC-UPD-PERSISTENCE-FAILED"
        };
        var heredados = principal is FalloActualizacionTipologiaException tipado ? tipado.FallosSecundarios : [];
        return new(codigo, "recovery", "CoordinarActualizacionTipologia", principal,
            codigoTecnico: (principal as FalloActualizacionTipologiaException)?.CodigoTecnico,
            fallosSecundarios: secundarios.Concat(heredados).Distinct().ToArray());
    }
}
