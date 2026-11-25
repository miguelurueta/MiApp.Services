using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Expone el soporte propio para inyectarlo en el coordinador sin acoplarlo a almacenamiento.</summary>
public interface IRegistroDurableXmlTipologia
{
    /// <summary>Adquiere la exclusión propia de todos los XML aplicables y conserva los handles en una sesión.</summary>
    /// <param name="expedientes">Recursos acreditados en servidor; no se aceptan rutas libres de la petición.</param>
    /// <param name="cancelacion">Cancela la espera y libera bloqueos adquiridos parcialmente.</param>
    /// <returns>Sesión que debe liberarse al resolver el recorrido SQL/XML; ausencia de exclusión produce fallo tipado.</returns>
    Task<ISesionRegistroDurableTipologia> AbrirRecursosXmlAsync(
        IReadOnlyList<ExpedienteActualizacionTipologia> expedientes, CancellationToken cancelacion);
}

/// <summary>Permite probar el coordinador con un contrato propio, conservando la exclusión hasta liberar la sesión.</summary>
public interface ISesionRegistroDurableTipologia : IDisposable
{
    /// <summary>Consulta registros concordantes sin interpretar corrupción como ausencia ni inferir commit.</summary>
    /// <returns>Pendientes de los recursos bloqueados; las contradicciones producen fallo tipado.</returns>
    IReadOnlyList<ManifiestoRecuperacionTipologia> ConsultarOperacionesPendientes();

    /// <summary>Prepara respaldo exacto, temporal y manifiestos antes de mutar el XML existente.</summary>
    /// <param name="identidad">Operación acreditada en servidor, independiente de la correlación HTTP.</param>
    /// <param name="descripcionTipologia">Texto acreditado del destino; null vacía únicamente el campo existente.</param>
    /// <param name="estadoSql">Plan y asociaciones acreditados que se conservarán para recuperar la operación.</param>
    /// <returns>Preparación durable sin prueba de commit ni autorización de reemplazo.</returns>
    ManifiestoRecuperacionTipologia PrepararMaterialOperacion(IdentidadRecuperacionTipologia identidad, string? descripcionTipologia,
        EstadoSqlRecuperacionTipologia? estadoSql = null);

    /// <summary>Registra la auditoría exacta devuelta por el escritor SQL antes de permitir un reemplazo.</summary>
    /// <param name="idOperacion">Identidad de una preparación bajo los recursos bloqueados.</param>
    /// <param name="auditoria">PK e identidades de la auditoría aún no confirmada.</param>
    /// <returns>Manifiesto con auditoría replicada; contradicciones o fallos conservan el pendiente.</returns>
    ManifiestoRecuperacionTipologia GuardarReferenciaAuditoria(Guid idOperacion, ReferenciaAuditoriaTipologia auditoria);

    /// <summary>Comprueba la publicación completa y los hashes antes de ceder al coordinador de reemplazos.</summary>
    /// <param name="idOperacion">Identidad de la preparación que deberá coincidir en cada copia.</param>
    /// <returns>Manifiesto íntegro o fallo tipado; no demuestra exclusión frente a escritores externos.</returns>
    ManifiestoRecuperacionTipologia AcreditarPreparacionParaReemplazo(Guid idOperacion);

    /// <summary>Reemplaza exclusivamente originales acreditados por sus temporales, conservando el material de recuperación.</summary>
    /// <param name="idOperacion">Operación cuya auditoría ya fue replicada antes del primer reemplazo.</param>
    void AplicarReemplazosPreparados(Guid idOperacion);

    /// <summary>Completa o restaura solo hashes conocidos después de que el coordinador acredite el resultado SQL.</summary>
    /// <param name="idOperacion">Identidad del material operativo conservado.</param>
    /// <param name="estadoSql">Resultado acreditado con conexión nueva y bloqueos; Indeterminada nunca autoriza cambios.</param>
    void ReconciliarRepresentacionesXml(Guid idOperacion, EstadoConfirmacionSqlTipologia estadoSql);

    /// <summary>Conserva el certificado terminal y limpia únicamente material propio después de comprobar coherencia.</summary>
    /// <param name="idOperacion">Operación ya resuelta por el coordinador.</param>
    /// <param name="estadoSql">Decisión SQL acreditada que determina los hashes finales exigidos.</param>
    /// <returns>True si también terminó la limpieza; false conserva material propio sin revocar la coherencia acreditada.</returns>
    bool FinalizarOperacionXml(Guid idOperacion, EstadoConfirmacionSqlTipologia estadoSql);
}

/// <summary>Abre exclusión física propia por recurso; no sustituye archivos ni administra transacciones SQL.</summary>
public sealed class RegistroDurableXmlTipologia : IRegistroDurableXmlTipologia
{
    private readonly IPreparadorXmlTipologiaDocumental _preparador;
    private readonly TimeSpan _esperaBloqueo;

    /// <summary>Recibe el preparador puntual y un plazo acotado para competir con otras instancias participantes.</summary>
    /// <param name="preparador">Validador que modifica únicamente una tipología existente.</param>
    /// <param name="esperaBloqueo">Plazo de cero a treinta segundos; null utiliza cinco segundos.</param>
    public RegistroDurableXmlTipologia(IPreparadorXmlTipologiaDocumental preparador, TimeSpan? esperaBloqueo = null)
    {
        _preparador = preparador ?? throw new ArgumentNullException(nameof(preparador));
        _esperaBloqueo = esperaBloqueo ?? TimeSpan.FromSeconds(5);
        if (_esperaBloqueo < TimeSpan.Zero || _esperaBloqueo > TimeSpan.FromSeconds(30))
            throw new ArgumentOutOfRangeException(nameof(esperaBloqueo));
    }

    /// <summary>Adquiere handles exclusivos en orden canónico y los conserva hasta liberar la sesión, incluso entre procesos.</summary>
    /// <param name="expedientes">Asociaciones completas acreditadas en servidor; solo se incluyen aquellas con XML aplicable.</param>
    /// <param name="cancelacion">Cancela la espera y libera cualquier handle ya adquirido.</param>
    /// <returns>Sesión dueña de los bloqueos; no escribe ni crea el XML del expediente.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">No se acredita un recurso o su soporte protegido/exclusivo.</exception>
    public async Task<ISesionRegistroDurableTipologia> AbrirRecursosXmlAsync(
        IReadOnlyList<ExpedienteActualizacionTipologia> expedientes, CancellationToken cancelacion)
    {
        var bloqueos = new List<FileStream>();
        try
        {
            var recursos = expedientes.Where(x => x.AplicaXml).ToArray();
            if (recursos.Length == 0 || recursos.Any(x => x.IdExpediente <= 0 || x.Indice?.IdIndice <= 0 ||
                x.Indice is null || string.IsNullOrWhiteSpace(x.RutaXml) || !Path.IsPathFullyQualified(x.RutaXml) ||
                !SesionRegistroDurableTipologia.ComparadorRutas.Equals(Path.GetFullPath(x.RutaXml), x.RutaXml) ||
                !string.Equals(Path.GetExtension(x.RutaXml), ".xml", StringComparison.OrdinalIgnoreCase)) ||
                recursos.Select(x => x.IdExpediente).Distinct().Count() != recursos.Length ||
                recursos.Select(x => x.RutaXml!).Distinct(SesionRegistroDurableTipologia.ComparadorRutas).Count() != recursos.Length)
                throw new IOException("TIPDOC_XML_RESOURCES_INVALID");
            recursos = recursos.OrderBy(x => x.RutaXml, SesionRegistroDurableTipologia.ComparadorRutas).ToArray();
            foreach (var recurso in recursos)
            {
                cancelacion.ThrowIfCancellationRequested();
                var xml = recurso.RutaXml!;
                ProteccionArchivosTipologia.ValidarArchivoFisico(xml);
                var directorio = SesionRegistroDurableTipologia.ObtenerDirectorioRecurso(xml);
                ProteccionArchivosTipologia.AcreditarDirectorioProtegido(directorio, xml);
                var rutaBloqueo = Path.Combine(directorio, "exclusion.lock");
                var limite = DateTime.UtcNow + _esperaBloqueo;
                while (true)
                {
                    cancelacion.ThrowIfCancellationRequested();
                    try
                    {
                        if (File.Exists(rutaBloqueo)) ProteccionArchivosTipologia.ValidarArchivoFisico(rutaBloqueo);
                        bloqueos.Add(new FileStream(rutaBloqueo, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
                        ProteccionArchivosTipologia.ProtegerArchivoOperativo(rutaBloqueo, xml);
                        break;
                    }
                    catch (IOException error) when ((error.HResult & 0xffff) is 32 or 33 or 11 && DateTime.UtcNow < limite)
                    {
                        await Task.Delay(50, cancelacion).ConfigureAwait(false);
                    }
                }
            }
            return new SesionRegistroDurableTipologia(recursos, bloqueos, _preparador);
        }
        catch (Exception error)
        {
            foreach (var bloqueo in bloqueos) bloqueo.Dispose();
            if (error is OperationCanceledException) throw;
            throw SesionRegistroDurableTipologia.CrearFalloRegistro(error);
        }
    }
}

/// <summary>Conserva material durable y pendientes bajo exclusión propia; ninguna marca local acredita el commit.</summary>
public sealed class SesionRegistroDurableTipologia : ISesionRegistroDurableTipologia
{
    internal static StringComparer ComparadorRutas => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private const int LimiteXml = 64 * 1024 * 1024;
    private const int LimiteManifiesto = 1024 * 1024;
    private static readonly JsonSerializerOptions OpcionesJson = new() { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private readonly IReadOnlyList<ExpedienteActualizacionTipologia> _recursos;
    private readonly IReadOnlyList<FileStream> _bloqueos;
    private readonly IPreparadorXmlTipologiaDocumental _preparador;
    private bool _liberada;
    private readonly Dictionary<Guid, string> _preparacionesAcreditadas = [];
    private readonly Dictionary<Guid, string> _auditoriasAcreditadas = [];

    /// <summary>Retiene los recursos ya acreditados y los handles adquiridos por el registro.</summary>
    /// <param name="recursos">Conjunto ordenado y sin duplicados que será contrastado contra cada manifiesto.</param>
    /// <param name="bloqueos">Handles físicos propiedad exclusiva de esta sesión.</param>
    /// <param name="preparador">Preparador puntual del XML existente.</param>
    internal SesionRegistroDurableTipologia(IReadOnlyList<ExpedienteActualizacionTipologia> recursos,
        IReadOnlyList<FileStream> bloqueos, IPreparadorXmlTipologiaDocumental preparador)
    {
        _recursos = recursos;
        _bloqueos = bloqueos;
        _preparador = preparador;
    }

    /// <summary>Descubre pendientes desde cualquier recurso; une una publicación parcial sin inferir el resultado SQL.</summary>
    /// <returns>Manifiestos concordantes; corrupción, rutas ajenas o auditorías contradictorias conservan el pendiente mediante error.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">El registro no permite una recuperación automática acreditada.</exception>
    public IReadOnlyList<ManifiestoRecuperacionTipologia> ConsultarOperacionesPendientes()
    {
        try
        {
            ObjectDisposedException.ThrowIf(_liberada, this);
            var pendientes = new Dictionary<Guid, ManifiestoRecuperacionTipologia>();
            foreach (var recurso in _recursos)
            foreach (var ruta in Directory.EnumerateFiles(ObtenerDirectorioRecurso(recurso.RutaXml!), "*.json"))
            {
                var manifiesto = LeerManifiestoProtegido(ruta);
                ValidarManifiestoAcreditado(manifiesto);
                ValidarAnclajeEnMemoria(manifiesto);
                if (Path.GetFileName(ruta) != manifiesto.Identidad.IdOperacion.ToString("N") + ".json")
                    throw new IOException("TIPDOC_MANIFEST_NAME_INVALID");
                if (pendientes.TryGetValue(manifiesto.Identidad.IdOperacion, out var anterior))
                {
                    if (!SonManifiestosConcordantes(anterior, manifiesto) ||
                        anterior.Estado is EstadoRegistroDurableTipologia.FinalizadaConfirmada or EstadoRegistroDurableTipologia.FinalizadaNoConfirmada &&
                        manifiesto.Estado is EstadoRegistroDurableTipologia.FinalizadaConfirmada or EstadoRegistroDurableTipologia.FinalizadaNoConfirmada && anterior.Estado != manifiesto.Estado ||
                        anterior.Auditoria is not null && manifiesto.Auditoria is not null &&
                        JsonSerializer.Serialize(anterior.Auditoria) != JsonSerializer.Serialize(manifiesto.Auditoria))
                        throw new IOException("TIPDOC_MANIFEST_CONTRADICTORY");
                    if (manifiesto.Auditoria is not null) pendientes[manifiesto.Identidad.IdOperacion] = manifiesto;
                }
                else pendientes.Add(manifiesto.Identidad.IdOperacion, manifiesto);
            }
            return pendientes.Values.ToArray();
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Valida todos los XML y conserva respaldo/temporal íntegros antes de publicar la preparación en cada recurso.</summary>
    /// <param name="identidad">Operación nueva generada en servidor, distinta de RequestId y acreditada por el caso de uso.</param>
    /// <param name="descripcionTipologia">Destino acreditado; null prepara la retirada del texto, sin eliminar el nodo.</param>
    /// <param name="estadoSql">Plan y asociaciones acreditados, opcional para preparaciones antiguas que aún no reemplazan archivos.</param>
    /// <returns>Manifiesto sin auditoría; todavía no autoriza reemplazos ni representa cambios SQL.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Hay pendientes, inconsistencia XML o falla la persistencia/protección.</exception>
    public ManifiestoRecuperacionTipologia PrepararMaterialOperacion(IdentidadRecuperacionTipologia identidad, string? descripcionTipologia,
        EstadoSqlRecuperacionTipologia? estadoSql = null)
    {
        try
        {
            if (ConsultarOperacionesPendientes().Count != 0) throw new IOException("TIPDOC_PENDING_OPERATION");
            ValidarIdentidadOperacion(identidad);
            if (_recursos.Any(x => x.Indice!.IdInventario != identidad.IdRegistroProduccionDocumental))
                throw new IOException("TIPDOC_INVENTORY_IDENTITY_INVALID");
            var preparados = _recursos.Select(recurso =>
            {
                var original = LeerArchivoAcotado(recurso.RutaXml!, LimiteXml);
                var nuevo = _preparador.PrepararCambioTipologiaXml(original, identidad.IdRegistroProduccionDocumental, descripcionTipologia).Contenido;
                return (Recurso: recurso, Original: original, Nuevo: nuevo);
            }).ToArray();
            var archivos = new List<ArchivoRecuperacionTipologia>();
            foreach (var preparado in preparados)
            {
                var xml = preparado.Recurso.RutaXml!;
                var respaldo = identidad.IdOperacion.ToString("N") + ".anterior.xml";
                var temporal = identidad.IdOperacion.ToString("N") + ".nuevo.xml";
                EscribirArchivoDurable(Path.Combine(ObtenerDirectorioRecurso(xml), respaldo), preparado.Original, xml);
                EscribirArchivoDurable(Path.Combine(ObtenerDirectorioRecurso(xml), temporal), preparado.Nuevo, xml);
                archivos.Add(new ArchivoRecuperacionTipologia
                {
                    IdExpediente = preparado.Recurso.IdExpediente, IdIndice = preparado.Recurso.Indice!.IdIndice, RutaXml = xml,
                    HashOriginal = ProteccionArchivosTipologia.CalcularHash(preparado.Original),
                    HashNuevo = ProteccionArchivosTipologia.CalcularHash(preparado.Nuevo),
                    RespaldoRelativo = respaldo, TemporalRelativo = temporal
                });
            }
            var manifiesto = new ManifiestoRecuperacionTipologia
            {
                Identidad = identidad, Estado = EstadoRegistroDurableTipologia.MaterialPreparado, Archivos = archivos,
                DescripcionTipologiaDestino = descripcionTipologia, EstadoSql = estadoSql
            };
            _preparacionesAcreditadas.Add(identidad.IdOperacion, SerializarPreparacionSinFase(manifiesto));
            PersistirManifiestoReplicado(manifiesto, primeraPublicacion: true);
            VerificarMaterialPreparado(manifiesto);
            return manifiesto;
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Persiste la PK e identidad exacta de auditoría en todas las copias antes de permitir el primer reemplazo.</summary>
    /// <param name="idOperacion">ID de una preparación existente bajo estos bloqueos.</param>
    /// <param name="auditoria">Referencia devuelta por el escritor SQL, todavía sin acreditar commit.</param>
    /// <returns>Manifiesto con auditoría; no representa confirmación ni ausencia de la transacción anterior.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">La identidad contradice la preparación o no se conservan todas las copias.</exception>
    public ManifiestoRecuperacionTipologia GuardarReferenciaAuditoria(Guid idOperacion, ReferenciaAuditoriaTipologia auditoria)
    {
        try
        {
            var pendientes = ConsultarOperacionesPendientes();
            if (pendientes.Count != 1 || pendientes[0].Identidad.IdOperacion != idOperacion)
                throw new IOException("TIPDOC_PENDING_IDENTITY_INVALID");
            var manifiesto = pendientes[0] with { Auditoria = auditoria, Estado = EstadoRegistroDurableTipologia.AuditoriaIdentificada };
            ValidarManifiestoAcreditado(manifiesto);
            if (pendientes[0].Auditoria is not null && JsonSerializer.Serialize(pendientes[0].Auditoria) != JsonSerializer.Serialize(auditoria))
                throw new IOException("TIPDOC_AUDIT_IDENTITY_CHANGED");
            VerificarMaterialPreparado(manifiesto);
            _auditoriasAcreditadas[idOperacion] = JsonSerializer.Serialize(auditoria);
            PersistirManifiestoReplicado(manifiesto, primeraPublicacion: false);
            AcreditarPreparacionParaReemplazo(idOperacion);
            return manifiesto;
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Exige auditoría replicada, material íntegro y hashes originales antes de ceder al coordinador de reemplazos.</summary>
    /// <param name="idOperacion">Identidad de la operación cuya preparación se comprueba.</param>
    /// <returns>Manifiesto acreditado en todos los recursos; no constituye un CAS frente a escritores ajenos al bloqueo propio.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Falta material, una publicación o el XML ya cambió.</exception>
    public ManifiestoRecuperacionTipologia AcreditarPreparacionParaReemplazo(Guid idOperacion)
    {
        try
        {
            ObjectDisposedException.ThrowIf(_liberada, this);
            ManifiestoRecuperacionTipologia? referencia = null;
            foreach (var recurso in _recursos)
            {
                var actual = LeerManifiestoProtegido(Path.Combine(ObtenerDirectorioRecurso(recurso.RutaXml!), idOperacion.ToString("N") + ".json"));
                ValidarManifiestoAcreditado(actual);
                ValidarAnclajeEnMemoria(actual);
                if (actual.Identidad.IdOperacion != idOperacion || actual.Auditoria is null ||
                    referencia is not null && JsonSerializer.Serialize(referencia, OpcionesJson) != JsonSerializer.Serialize(actual, OpcionesJson))
                    throw new IOException("TIPDOC_AUDIT_NOT_FULLY_PUBLISHED");
                referencia = actual;
            }
            VerificarMaterialPreparado(referencia!);
            return referencia!;
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Aplica los temporales sin consumirlos y verifica cada resultado antes de ceder la decisión de commit.</summary>
    /// <param name="idOperacion">Preparación con auditoría e identidad SQL acreditadas.</param>
    public void AplicarReemplazosPreparados(Guid idOperacion)
    {
        try
        {
            var manifiesto = AcreditarPreparacionParaReemplazo(idOperacion);
            ValidarMaterialReconciliable(manifiesto);
            foreach (var archivo in manifiesto.Archivos)
                SustituirXmlConHashEsperado(archivo, archivo.HashOriginal, archivo.HashNuevo, archivo.TemporalRelativo);
            ComprobarHashesFinales(manifiesto, EstadoConfirmacionSqlTipologia.Confirmada);
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Conserva terceros estados y usa únicamente material íntegro que representa el cambio puntual permitido.</summary>
    /// <param name="idOperacion">Operación pendiente del recurso bloqueado.</param>
    /// <param name="estadoSql">Evidencia obtenida tras resolver la transacción previa y releer SQL.</param>
    public void ReconciliarRepresentacionesXml(Guid idOperacion, EstadoConfirmacionSqlTipologia estadoSql)
    {
        try
        {
            if (estadoSql == EstadoConfirmacionSqlTipologia.Indeterminada || !Enum.IsDefined(estadoSql))
                throw new IOException("TIPDOC_SQL_UNRESOLVED");
            var manifiesto = ObtenerOperacionPendiente(idOperacion);
            ValidarMaterialReconciliable(manifiesto);
            if (estadoSql == EstadoConfirmacionSqlTipologia.Confirmada && manifiesto.Auditoria is null)
                throw new IOException("TIPDOC_AUDIT_REQUIRED");
            foreach (var archivo in manifiesto.Archivos)
            {
                var hash = ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml));
                if (hash != archivo.HashOriginal && hash != archivo.HashNuevo) throw new IOException("TIPDOC_FOREIGN_XML_HASH");
                if (manifiesto.Auditoria is null && hash != archivo.HashOriginal) throw new IOException("TIPDOC_AUDIT_REQUIRED");
            }
            foreach (var archivo in manifiesto.Archivos)
            {
                if (estadoSql == EstadoConfirmacionSqlTipologia.Confirmada)
                    SustituirXmlConHashEsperado(archivo, archivo.HashOriginal, archivo.HashNuevo, archivo.TemporalRelativo);
                else SustituirXmlConHashEsperado(archivo, archivo.HashNuevo, archivo.HashOriginal, archivo.RespaldoRelativo);
            }
            ComprobarHashesFinales(manifiesto, estadoSql);
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
    }

    /// <summary>Cierra todas las copias antes de limpiar; una caída durante el cierre deja JSON pendiente recuperable.</summary>
    /// <param name="idOperacion">Identidad de la operación que se finaliza.</param>
    /// <param name="estadoSql">Resultado SQL acreditado, nunca una inferencia de la igualdad de tipología.</param>
    /// <returns>True con limpieza completa; false cuando solo queda material operativo propio por limpiar.</returns>
    public bool FinalizarOperacionXml(Guid idOperacion, EstadoConfirmacionSqlTipologia estadoSql)
    {
        ManifiestoRecuperacionTipologia manifiesto;
        try
        {
            if (estadoSql == EstadoConfirmacionSqlTipologia.Indeterminada || !Enum.IsDefined(estadoSql)) throw new IOException("TIPDOC_SQL_UNRESOLVED");
            manifiesto = ObtenerOperacionPendiente(idOperacion);
            if (estadoSql == EstadoConfirmacionSqlTipologia.Confirmada && manifiesto.Auditoria is null) throw new IOException("TIPDOC_AUDIT_REQUIRED");
            ComprobarHashesFinales(manifiesto, estadoSql);
            manifiesto = manifiesto with { Estado = estadoSql == EstadoConfirmacionSqlTipologia.Confirmada
                ? EstadoRegistroDurableTipologia.FinalizadaConfirmada : EstadoRegistroDurableTipologia.FinalizadaNoConfirmada };
            PersistirManifiestoReplicado(manifiesto, primeraPublicacion: false);
            foreach (var recurso in _recursos)
            {
                var ruta = Path.Combine(ObtenerDirectorioRecurso(recurso.RutaXml!), idOperacion.ToString("N") + ".json");
                if (File.Exists(ruta)) File.Move(ruta, Path.ChangeExtension(ruta, ".finalizada"), overwrite: false);
            }
        }
        catch (Exception error) { throw CrearFalloRegistro(error); }
        var limpiado = true;
        foreach (var archivo in manifiesto.Archivos)
        foreach (var material in new[] { (archivo.RespaldoRelativo, archivo.HashOriginal), (archivo.TemporalRelativo, archivo.HashNuevo) })
        {
            try
            {
                var ruta = Path.Combine(ObtenerDirectorioRecurso(archivo.RutaXml), material.Item1);
                if (!File.Exists(ruta)) continue;
                if (ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(ruta, LimiteXml)) != material.Item2)
                { limpiado = false; continue; }
                File.Delete(ruta);
            }
            catch (IOException) { limpiado = false; }
            catch (UnauthorizedAccessException) { limpiado = false; }
        }
        return limpiado;
    }

    /// <summary>Selecciona una operación pendiente inequívoca sin aceptar un manifiesto aportado por el llamador.</summary>
    /// <param name="idOperacion">ID servidor del registro durable.</param>
    /// <returns>Registro acreditado bajo los bloqueos actuales.</returns>
    private ManifiestoRecuperacionTipologia ObtenerOperacionPendiente(Guid idOperacion)
    {
        var pendientes = ConsultarOperacionesPendientes();
        if (pendientes.Count != 1 || pendientes[0].Identidad.IdOperacion != idOperacion) throw new IOException("TIPDOC_PENDING_IDENTITY_INVALID");
        return pendientes[0];
    }

    /// <summary>Impide sustituir el plan, los hashes o la PK acreditados dentro de una petición mediante edición del journal.</summary>
    /// <param name="manifiesto">Registro leído de disco; tras reinicio el recuperador deberá anclarlo contra SQL antes de escribir.</param>
    private void ValidarAnclajeEnMemoria(ManifiestoRecuperacionTipologia manifiesto)
    {
        var id = manifiesto.Identidad.IdOperacion;
        if (_preparacionesAcreditadas.TryGetValue(id, out var esperado) && esperado != SerializarPreparacionSinFase(manifiesto) ||
            manifiesto.Auditoria is not null && _auditoriasAcreditadas.TryGetValue(id, out var auditoria) &&
            auditoria != JsonSerializer.Serialize(manifiesto.Auditoria)) throw new IOException("TIPDOC_MANIFEST_ANCHOR_MISMATCH");
    }

    /// <summary>Conserva una huella lógica inmutable de las fuentes acreditadas, permitiendo únicamente avanzar fase/auditoría.</summary>
    /// <param name="manifiesto">Preparación interna del servidor o copia leída para contrastar.</param>
    /// <returns>JSON canónico privado sin la fase monotónica ni referencia de auditoría.</returns>
    private static string SerializarPreparacionSinFase(ManifiestoRecuperacionTipologia manifiesto) =>
        JsonSerializer.Serialize(manifiesto with { Auditoria = null, Estado = EstadoRegistroDurableTipologia.MaterialPreparado }, OpcionesJson);

    /// <summary>Contrasta hashes y vuelve a preparar el cambio para impedir recuperar mediante un XML reconstruido o ajeno.</summary>
    /// <param name="manifiesto">Registro ya acreditado del recurso bloqueado.</param>
    private void ValidarMaterialReconciliable(ManifiestoRecuperacionTipologia manifiesto)
    {
        if (manifiesto.EstadoSql is null) throw new IOException("TIPDOC_SQL_PLAN_REQUIRED");
        foreach (var archivo in manifiesto.Archivos)
        {
            var directorio = ObtenerDirectorioRecurso(archivo.RutaXml);
            var respaldo = LeerArchivoAcotado(Path.Combine(directorio, archivo.RespaldoRelativo), LimiteXml);
            var nuevo = LeerArchivoAcotado(Path.Combine(directorio, archivo.TemporalRelativo), LimiteXml);
            if (ProteccionArchivosTipologia.CalcularHash(respaldo) != archivo.HashOriginal ||
                ProteccionArchivosTipologia.CalcularHash(nuevo) != archivo.HashNuevo ||
                !_preparador.PrepararCambioTipologiaXml(respaldo, manifiesto.Identidad.IdRegistroProduccionDocumental,
                    manifiesto.DescripcionTipologiaDestino).Contenido.AsSpan().SequenceEqual(nuevo))
                throw new IOException("TIPDOC_RECOVERY_MATERIAL_INVALID");
        }
    }

    /// <summary>Reemplaza solo un hash esperado; una representación ya correcta se conserva sin reescribir.</summary>
    /// <param name="archivo">Recurso acreditado y sus hashes conocidos.</param>
    /// <param name="hashEsperado">Único estado desde el que se permite escribir.</param>
    /// <param name="hashDestino">Estado final que se comprobará.</param>
    /// <param name="materialRelativo">Temporal o respaldo propio, validado contra el manifiesto.</param>
    private static void SustituirXmlConHashEsperado(ArchivoRecuperacionTipologia archivo, string hashEsperado, string hashDestino, string materialRelativo)
    {
        var actual = ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml));
        if (actual == hashDestino) return;
        if (actual != hashEsperado) throw new IOException("TIPDOC_FOREIGN_XML_HASH");
        var directorio = ObtenerDirectorioRecurso(archivo.RutaXml);
        var contenido = LeerArchivoAcotado(Path.Combine(directorio, materialRelativo), LimiteXml);
        if (ProteccionArchivosTipologia.CalcularHash(contenido) != hashDestino) throw new IOException("TIPDOC_RECOVERY_MATERIAL_INVALID");
        var candidato = Path.Combine(directorio, materialRelativo + "." + Guid.NewGuid().ToString("N") + ".replace");
        EscribirArchivoDurable(candidato, contenido, archivo.RutaXml);
        if (ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml)) != hashEsperado)
            throw new IOException("TIPDOC_FOREIGN_XML_HASH");
        File.Move(candidato, archivo.RutaXml, overwrite: true);
        if (ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml)) != hashDestino)
            throw new IOException("TIPDOC_REPLACEMENT_READBACK_MISMATCH");
    }

    /// <summary>Exige coherencia de todos los archivos antes de confirmar SQL o cerrar la preparación.</summary>
    /// <param name="manifiesto">Conjunto completo acreditado.</param>
    /// <param name="estadoSql">Decisión acreditada que determina la representación final.</param>
    private static void ComprobarHashesFinales(ManifiestoRecuperacionTipologia manifiesto, EstadoConfirmacionSqlTipologia estadoSql)
    {
        foreach (var archivo in manifiesto.Archivos)
            if (ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml)) !=
                (estadoSql == EstadoConfirmacionSqlTipologia.Confirmada ? archivo.HashNuevo : archivo.HashOriginal))
                throw new IOException("TIPDOC_FINAL_HASH_MISMATCH");
    }

    /// <summary>Libera exclusivamente los handles propios; conserva manifiestos y respaldos para otro proceso.</summary>
    /// <remarks>Nombre impuesto por System.IDisposable.Dispose; excepción de compatibilidad LEG-07.</remarks>
    public void Dispose()
    {
        if (_liberada) return;
        _liberada = true;
        foreach (var bloqueo in _bloqueos) bloqueo.Dispose();
    }

    /// <summary>Deriva un directorio por XML canónico sin incorporar nombres suministrados por el cliente.</summary>
    /// <param name="xml">Ruta absoluta canónica acreditada del recurso existente.</param>
    /// <returns>Directorio propio en el mismo filesystem que el XML.</returns>
    internal static string ObtenerDirectorioRecurso(string xml)
    {
        var clave = OperatingSystem.IsWindows() ? xml.ToUpperInvariant() : xml;
        return Path.Combine(Path.GetDirectoryName(xml)!, ".tipdoc-actualizacion-" + ProteccionArchivosTipologia.CalcularHash(Encoding.UTF8.GetBytes(clave)));
    }

    /// <summary>Conserva la causa privada con un código controlado, sin publicar rutas ni mensajes de IO.</summary>
    /// <param name="causa">Fallo de preparación, protección o lectura durable.</param>
    /// <returns>Fallo propio o el mismo fallo tipado sin perder su cadena.</returns>
    internal static FalloActualizacionTipologiaException CrearFalloRegistro(Exception causa) => causa as FalloActualizacionTipologiaException ??
        new("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "PrepararRecuperacionTipologia", causa);

    /// <summary>Contrasta identidad y nombres internos sin interpretar datos operativos como entradas libres.</summary>
    /// <param name="identidad">Identidad que deberá autorizarse también al consultar SQL durante la recuperación.</param>
    private static void ValidarIdentidadOperacion(IdentidadRecuperacionTipologia identidad)
    {
        if (identidad.IdOperacion == Guid.Empty || identidad.IdDocumento <= 0 || identidad.IdRegistroProduccionDocumental <= 0 ||
            identidad.UsuarioId <= 0 || identidad.Contexto is not ("WORKFLOW" or "RADICACION") ||
            string.IsNullOrWhiteSpace(identidad.AliasDocumental) || identidad.AliasDocumental.Length > 128 ||
            identidad.AliasDocumental.Any(char.IsControl) || identidad.NombreGabinete.Length is < 1 or > 64 ||
            !identidad.NombreGabinete.All(x => char.IsAsciiLetterOrDigit(x) || x == '_'))
            throw new IOException("TIPDOC_OPERATION_IDENTITY_INVALID");
    }

    /// <summary>Rechaza recursos ajenos, referencias relativas manipuladas y estados/auditorías incompatibles.</summary>
    /// <param name="manifiesto">Registro leído desde un directorio propio bajo bloqueo; todavía no confiable.</param>
    private void ValidarManifiestoAcreditado(ManifiestoRecuperacionTipologia manifiesto)
    {
        ValidarIdentidadOperacion(manifiesto.Identidad);
        if (manifiesto.Formato != "TIPDOC-XML-1" || !Enum.IsDefined(manifiesto.Estado) || manifiesto.Archivos.Count != _recursos.Count ||
            (manifiesto.Estado is EstadoRegistroDurableTipologia.AuditoriaIdentificada or EstadoRegistroDurableTipologia.FinalizadaConfirmada && manifiesto.Auditoria is null) ||
            (manifiesto.Estado == EstadoRegistroDurableTipologia.MaterialPreparado && manifiesto.Auditoria is not null))
            throw new IOException("TIPDOC_MANIFEST_INVALID");
        if (manifiesto.EstadoSql is { } estado && (estado.Plan.Anterior.IdDocumento != manifiesto.Identidad.IdDocumento ||
            estado.Plan.Anterior.IdRegistroProduccionDocumental != manifiesto.Identidad.IdRegistroProduccionDocumental ||
            estado.Plan.Anterior.NombreGabinete != manifiesto.Identidad.NombreGabinete || string.IsNullOrWhiteSpace(estado.Radicado)))
            throw new IOException("TIPDOC_MANIFEST_SQL_IDENTITY_INVALID");
        for (var i = 0; i < _recursos.Count; i++)
        {
            var archivo = manifiesto.Archivos[i];
            var recurso = _recursos[i];
            if (!ComparadorRutas.Equals(archivo.RutaXml, recurso.RutaXml) || archivo.IdExpediente != recurso.IdExpediente ||
                archivo.IdIndice != recurso.Indice!.IdIndice || recurso.Indice.IdInventario != manifiesto.Identidad.IdRegistroProduccionDocumental ||
                archivo.RespaldoRelativo != manifiesto.Identidad.IdOperacion.ToString("N") + ".anterior.xml" ||
                archivo.TemporalRelativo != manifiesto.Identidad.IdOperacion.ToString("N") + ".nuevo.xml" ||
                archivo.HashOriginal.Length != 64 || archivo.HashNuevo.Length != 64 ||
                !archivo.HashOriginal.All(Uri.IsHexDigit) || !archivo.HashNuevo.All(Uri.IsHexDigit))
                throw new IOException("TIPDOC_MANIFEST_RESOURCES_INVALID");
        }
        if (manifiesto.Auditoria is { } auditoria && (auditoria.IdAuditoriaInventario <= 0 ||
            auditoria.IdOperacion != manifiesto.Identidad.IdOperacion || auditoria.IdDocumento != manifiesto.Identidad.IdDocumento ||
            auditoria.IdRegistroProduccionDocumental != manifiesto.Identidad.IdRegistroProduccionDocumental ||
            auditoria.NombreGabinete != manifiesto.Identidad.NombreGabinete || auditoria.UsuarioId != manifiesto.Identidad.UsuarioId ||
            auditoria.Contexto != manifiesto.Identidad.Contexto)) throw new IOException("TIPDOC_AUDIT_IDENTITY_INVALID");
    }

    /// <summary>Compara preparación ignorando únicamente la fase monotónica de publicación de auditoría.</summary>
    /// <param name="anterior">Copia descubierta previamente en otro recurso.</param>
    /// <param name="actual">Copia que se contrasta sin preferir silenciosamente cambios de contenido.</param>
    /// <returns>True solo cuando identidad, recursos y material son idénticos.</returns>
    private static bool SonManifiestosConcordantes(ManifiestoRecuperacionTipologia anterior, ManifiestoRecuperacionTipologia actual) =>
        JsonSerializer.Serialize(anterior with { Auditoria = null, Estado = EstadoRegistroDurableTipologia.MaterialPreparado }, OpcionesJson) ==
        JsonSerializer.Serialize(actual with { Auditoria = null, Estado = EstadoRegistroDurableTipologia.MaterialPreparado }, OpcionesJson);

    /// <summary>Verifica los tres contenidos antes de autorizar un reemplazo futuro; no restaura ni sobrescribe el XML.</summary>
    /// <param name="manifiesto">Preparación acreditada para estos recursos.</param>
    private void VerificarMaterialPreparado(ManifiestoRecuperacionTipologia manifiesto)
    {
        ValidarManifiestoAcreditado(manifiesto);
        foreach (var archivo in manifiesto.Archivos)
        {
            var directorio = ObtenerDirectorioRecurso(archivo.RutaXml);
            if (ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(archivo.RutaXml, LimiteXml)) != archivo.HashOriginal ||
                ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(Path.Combine(directorio, archivo.RespaldoRelativo), LimiteXml)) != archivo.HashOriginal ||
                ProteccionArchivosTipologia.CalcularHash(LeerArchivoAcotado(Path.Combine(directorio, archivo.TemporalRelativo), LimiteXml)) != archivo.HashNuevo)
                throw new IOException("TIPDOC_PREPARATION_HASH_MISMATCH");
        }
    }

    /// <summary>Publica cada copia mediante archivo nuevo, flush físico y sustitución atómica en su propio directorio.</summary>
    /// <param name="manifiesto">Preparación validada que no incluye contenido documental ni secretos.</param>
    /// <param name="primeraPublicacion">True exige ausencia de un manifiesto anterior con el mismo ID.</param>
    private void PersistirManifiestoReplicado(ManifiestoRecuperacionTipologia manifiesto, bool primeraPublicacion)
    {
        ValidarManifiestoAcreditado(manifiesto);
        var contenido = JsonSerializer.SerializeToUtf8Bytes(manifiesto, OpcionesJson);
        if (contenido.Length > LimiteManifiesto) throw new IOException("TIPDOC_MANIFEST_SIZE_INVALID");
        foreach (var recurso in _recursos)
        {
            var destino = Path.Combine(ObtenerDirectorioRecurso(recurso.RutaXml!), manifiesto.Identidad.IdOperacion.ToString("N") + ".json");
            var temporal = destino + "." + Guid.NewGuid().ToString("N") + ".write";
            EscribirArchivoDurable(temporal, contenido, recurso.RutaXml!);
            if (primeraPublicacion) File.Move(temporal, destino, overwrite: false);
            else
            {
                if (!File.Exists(destino))
                {
                    var cerrado = Path.ChangeExtension(destino, ".finalizada");
                    if (!File.Exists(cerrado))
                    {
                        File.Move(temporal, destino, overwrite: false);
                        if (!LeerArchivoAcotado(destino, LimiteManifiesto).AsSpan().SequenceEqual(contenido)) throw new IOException("TIPDOC_MANIFEST_READBACK_MISMATCH");
                        continue;
                    }
                    if (!LeerArchivoAcotado(cerrado, LimiteManifiesto).AsSpan().SequenceEqual(contenido)) throw new IOException("TIPDOC_CLOSED_MANIFEST_MISMATCH");
                    File.Delete(temporal);
                    continue;
                }
                ProteccionArchivosTipologia.ValidarArchivoFisico(destino);
                File.Replace(temporal, destino, destinationBackupFileName: null);
            }
            if (!File.ReadAllBytes(destino).AsSpan().SequenceEqual(contenido)) throw new IOException("TIPDOC_MANIFEST_READBACK_MISMATCH");
        }
    }

    /// <summary>Lee JSON acotado y rechaza campos repetidos antes de deserializar para evitar interpretación ambigua.</summary>
    /// <param name="ruta">Ubicación propia derivada del recurso acreditado.</param>
    /// <returns>Registro todavía sujeto a validación de identidad, recursos y fase.</returns>
    internal static ManifiestoRecuperacionTipologia LeerManifiestoProtegido(string ruta)
    {
        var contenido = LeerArchivoAcotado(ruta, LimiteManifiesto);
        using var json = JsonDocument.Parse(contenido);
        ValidarPropiedadesUnicas(json.RootElement);
        return JsonSerializer.Deserialize<ManifiestoRecuperacionTipologia>(contenido, OpcionesJson) ?? throw new IOException("TIPDOC_MANIFEST_NULL");
    }

    /// <summary>Detecta duplicados recursivos sin permitir que el último valor sustituya una identidad previa.</summary>
    /// <param name="elemento">Elemento JSON acotado por tamaño y profundidad del parser.</param>
    private static void ValidarPropiedadesUnicas(JsonElement elemento)
    {
        if (elemento.ValueKind == JsonValueKind.Object)
        {
            var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var propiedad in elemento.EnumerateObject())
            {
                if (!nombres.Add(propiedad.Name)) throw new JsonException("TIPDOC_MANIFEST_DUPLICATE");
                ValidarPropiedadesUnicas(propiedad.Value);
            }
        }
        else if (elemento.ValueKind == JsonValueKind.Array)
            foreach (var hijo in elemento.EnumerateArray()) ValidarPropiedadesUnicas(hijo);
    }

    /// <summary>Lee únicamente archivos físicos existentes y acotados mientras impide su modificación durante la lectura.</summary>
    /// <param name="ruta">Ruta validada por recursos o nombres propios, nunca por texto libre de HTTP.</param>
    /// <param name="limite">Máximo de bytes permitido para XML o manifiesto.</param>
    /// <returns>Copia completa de bytes; vacío, crecimiento o exceso de tamaño producen rechazo.</returns>
    private static byte[] LeerArchivoAcotado(string ruta, int limite)
    {
        ProteccionArchivosTipologia.ValidarArchivoFisico(ruta);
        using var archivo = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (archivo.Length is <= 0 || archivo.Length > limite) throw new IOException("TIPDOC_FILE_SIZE_INVALID");
        var contenido = new byte[(int)archivo.Length];
        archivo.ReadExactly(contenido);
        if (archivo.ReadByte() != -1) throw new IOException("TIPDOC_FILE_CHANGED_DURING_READ");
        return contenido;
    }

    /// <summary>Crea material propio sin sobrescribir archivos previos, aplica protección y fuerza la escritura al dispositivo.</summary>
    /// <param name="ruta">Nombre propio nuevo bajo el directorio protegido del XML.</param>
    /// <param name="contenido">Material operativo privado; nunca se incorpora a logs ni respuestas.</param>
    /// <param name="xml">Recurso existente cuya protección se conserva.</param>
    private static void EscribirArchivoDurable(string ruta, byte[] contenido, string xml)
    {
        using var archivo = new FileStream(ruta, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough);
        ProteccionArchivosTipologia.ProtegerArchivoOperativo(ruta, xml);
        archivo.Write(contenido);
        archivo.Flush(flushToDisk: true);
    }
}
