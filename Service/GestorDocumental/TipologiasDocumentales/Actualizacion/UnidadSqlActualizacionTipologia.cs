using System.Data;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales.Actualizacion;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Conserva transacciones y bloqueos de autorización hasta la decisión SQL/XML del coordinador.</summary>
public interface ITrabajoSqlActualizacionTipologia : IDisposable
{
    PreparacionTransaccionalTipologia Preparacion { get; }
    /// <summary>Ejecuta el escritor existente sin confirmar su transacción.</summary>
    /// <param name="cambiaXml">Cambio real acreditado por el preparador XML.</param>
    /// <param name="cancelacion">Cancelación antes de confirmar, sin omitir la resolución posterior.</param>
    /// <returns>Referencia de auditoría no confirmada o ausencia acreditada de cambio.</returns>
    Task<ResultadoEscrituraTipologia> AplicarCambiosSqlAsync(bool cambiaXml, CancellationToken cancelacion);
    /// <summary>Solicita commit documental conservando la transacción Workflow de solo lectura hasta el cierre.</summary>
    void ConfirmarCambiosSql();
    /// <summary>Solicita rollback documental; un fallo no acredita que haya terminado la transacción.</summary>
    void RevertirCambiosSql();
    /// <summary>Cierra todos los handles sin ocultar errores secundarios; una segunda llamada no repite efectos.</summary>
    /// <returns>Fallos privados de cierre para conservarlos junto a la causa principal.</returns>
    IReadOnlyList<Exception> CerrarConexionesSql();
}

/// <summary>Retiene los bloqueos de la comprobación nueva mientras se decide sobre archivos.</summary>
public interface IResultadoSqlActualizacionTipologia : IDisposable
{
    EstadoConfirmacionSqlTipologia Estado { get; }
    /// <summary>Libera la lectura bloqueada únicamente después de completar la resolución de archivos.</summary>
    /// <returns>Fallos privados de cierre, sin sustituir la causa principal.</returns>
    IReadOnlyList<Exception> CerrarConexionesSql();
}

/// <summary>Abre trabajo y comprobaciones nuevas sobre aliases acreditados, sin publicar cadenas de conexión.</summary>
public interface IUnidadSqlActualizacionTipologia
{
    /// <summary>Relee todos los controles sobre transacciones nuevas y conserva sus bloqueos.</summary>
    /// <param name="solicitud">Contrato WF/RA normalizado.</param>
    /// <param name="idDocumento">Documento dentro del contexto solicitado.</param>
    /// <param name="idOperacion">GUID servidor de la operación.</param>
    /// <param name="cancelacion">Cancelación antes de las mutaciones.</param>
    /// <returns>Trabajo acreditado o fallo con todas las conexiones resueltas/cerradas.</returns>
    Task<ITrabajoSqlActualizacionTipologia> AbrirTrabajoSqlAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, Guid idOperacion, CancellationToken cancelacion);

    /// <summary>Espera los bloqueos de documento/inventario en una conexión nueva y contrasta auditoría y todas las representaciones SQL.</summary>
    /// <param name="preparacion">Estado acreditado antes de escribir, conservado por servidor.</param>
    /// <param name="auditoria">Referencia exacta si el escritor la devolvió; null solo antes de solicitar commit.</param>
    /// <param name="cancelacion">Cancelación de la comprobación; durante resolución se usa un token independiente de HTTP.</param>
    /// <returns>Resultado con bloqueos retenidos; ausencia de auditoría nunca se infiere mientras la transacción anterior siga activa.</returns>
    Task<IResultadoSqlActualizacionTipologia> AcreditarResultadoSqlAsync(PreparacionTransaccionalTipologia preparacion,
        ReferenciaAuditoriaTipologia? auditoria, CancellationToken cancelacion);

    /// <summary>Resuelve las asociaciones reales del documento antes de aceptar rutas procedentes de un journal.</summary>
    /// <param name="alias">Alias configurado del barrido o del principal; debe coincidir con el registro.</param>
    /// <param name="manifiesto">Candidato todavía no autorizado para modificar archivos.</param>
    /// <param name="cancelacion">Cancelación de la lectura preliminar.</param>
    /// <returns>Recursos acreditados desde SQL, liberando la transacción antes de adquirir archivos.</returns>
    Task<IReadOnlyList<ExpedienteActualizacionTipologia>> ResolverRecursosRecuperacionAsync(string alias,
        ManifiestoRecuperacionTipologia manifiesto, CancellationToken cancelacion);

    /// <summary>Reacredita el estado del journal tras reinicio, incluyendo el contenido completo de la auditoría confirmada.</summary>
    /// <param name="alias">Alias configurado desde el servidor.</param>
    /// <param name="manifiesto">Registro releído bajo los bloqueos físicos de sus recursos reales.</param>
    /// <param name="cancelacion">Cancelación; no transforma fallo de lectura en auditoría ausente.</param>
    /// <returns>Resultado que conserva bloqueos SQL durante completar/restaurar archivos.</returns>
    Task<IResultadoSqlActualizacionTipologia> AcreditarRecuperacionSqlAsync(string alias,
        ManifiestoRecuperacionTipologia manifiesto, CancellationToken cancelacion);
}

/// <summary>Gestiona únicamente las transacciones propias de actualización y reutiliza los lectores/escritor existentes.</summary>
public sealed class UnidadSqlActualizacionTipologia : IUnidadSqlActualizacionTipologia
{
    private readonly IDbConnectionFactory _conexiones;
    private readonly IAutorizacionActualizacionTipologiaService _autorizacion;
    private readonly IPreparadorTransaccionalTipologia _preparador;
    private readonly IEscrituraActualizacionTipologiaRepository _escritura;
    private readonly IDocumentoInventarioTipologiaRepository _documentos;
    private readonly IExpedienteActualizacionTipologiaRepository _expedientes;
    private readonly IEvidenciaAuditoriaTipologiaRepository _auditorias;

    /// <summary>Recibe infraestructura existente y componentes propios sin alterar almacenamiento.</summary>
    /// <param name="conexiones">Fábrica multiplex existente; solo se aceptan aliases configurados.</param>
    /// <param name="autorizacion">Resuelve capacidad y aliases del principal antes de abrir conexiones.</param>
    /// <param name="preparador">Compone todos los controles transaccionales.</param>
    /// <param name="escritura">Escritor sin commit ni rollback propios.</param>
    /// <param name="documentos">Relectura bloqueada de documento/inventario.</param>
    /// <param name="expedientes">Relectura del conjunto completo de asociaciones e índices.</param>
    /// <param name="auditorias">Lector de la identidad exacta de commit.</param>
    public UnidadSqlActualizacionTipologia(IDbConnectionFactory conexiones, IAutorizacionActualizacionTipologiaService autorizacion,
        IPreparadorTransaccionalTipologia preparador, IEscrituraActualizacionTipologiaRepository escritura,
        IDocumentoInventarioTipologiaRepository documentos, IExpedienteActualizacionTipologiaRepository expedientes,
        IEvidenciaAuditoriaTipologiaRepository auditorias)
    { _conexiones = conexiones; _autorizacion = autorizacion; _preparador = preparador; _escritura = escritura;
      _documentos = documentos; _expedientes = expedientes; _auditorias = auditorias; }

    /// <summary>Abre conexiones distintas por módulo y acredita nuevamente los controles antes de devolver trabajo.</summary>
    /// <param name="solicitud">Petición validada del recorrido nuevo.</param>
    /// <param name="idDocumento">Documento positivo solicitado.</param>
    /// <param name="idOperacion">Operación generada en servidor.</param>
    /// <param name="cancelacion">Cancelación propagada antes de mutaciones.</param>
    /// <returns>Trabajo que conserva ambos juegos de bloqueos hasta resolver la escritura.</returns>
    public async Task<ITrabajoSqlActualizacionTipologia> AbrirTrabajoSqlAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, Guid idOperacion, CancellationToken cancelacion)
    {
        var sesion = new SesionSqlTipologia(_escritura);
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            var actor = _autorizacion.ResolverActorAutorizado(solicitud.Contexto);
            sesion.Conexion = await AbrirAliasAcreditadoAsync(actor.AliasDocumental).ConfigureAwait(false);
            sesion.Transaccion = sesion.Conexion.BeginTransaction(IsolationLevel.ReadCommitted);
            if (actor.Contexto == "WORKFLOW")
            {
                sesion.ConexionWorkflow = await AbrirAliasAcreditadoAsync(actor.AliasWorkflow!).ConfigureAwait(false);
                if (ReferenceEquals(sesion.Conexion, sesion.ConexionWorkflow)) throw CrearFalloSql();
                sesion.TransaccionWorkflow = sesion.ConexionWorkflow.BeginTransaction(IsolationLevel.ReadCommitted);
            }
            sesion.Preparacion = await _preparador.AcreditarPlanTransaccionalAsync(solicitud, idDocumento, idOperacion,
                sesion.Conexion, sesion.Transaccion, sesion.ConexionWorkflow, sesion.TransaccionWorkflow, cancelacion).ConfigureAwait(false);
            if (sesion.Preparacion.Actor != actor) throw CrearFalloSql();
            return sesion;
        }
        catch (Exception causa)
        {
            var secundarios = sesion.CerrarConexionesSql();
            if (secundarios.Count == 0) throw;
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "CoordinarActualizacionTipologia",
                causa, fallosSecundarios: secundarios);
        }
    }

    /// <summary>Relee con bloqueos nuevos y contrasta valores completos; no usa igualdad de ID como prueba de commit.</summary>
    /// <param name="preparacion">Plan y asociaciones acreditados antes de escribir.</param>
    /// <param name="auditoria">Referencia exacta del escritor o null si nunca se solicitó commit.</param>
    /// <param name="cancelacion">Cancelación de esta comprobación independiente.</param>
    /// <returns>Evidencia con bloqueos retenidos para completar/restaurar XML o mantener el pendiente.</returns>
    public async Task<IResultadoSqlActualizacionTipologia> AcreditarResultadoSqlAsync(PreparacionTransaccionalTipologia preparacion,
        ReferenciaAuditoriaTipologia? auditoria, CancellationToken cancelacion)
    {
        var sesion = new SesionSqlTipologia(_escritura) { Preparacion = preparacion };
        try
        {
            if (auditoria is not null && (auditoria.IdOperacion != preparacion.Auditoria.IdOperacion ||
                auditoria.IdDocumento != preparacion.Plan.Anterior.IdDocumento ||
                auditoria.IdRegistroProduccionDocumental != preparacion.Plan.Anterior.IdRegistroProduccionDocumental ||
                auditoria.NombreGabinete != preparacion.Plan.Anterior.NombreGabinete ||
                auditoria.UsuarioId != preparacion.Actor.UsuarioGestionId || auditoria.Contexto != preparacion.Actor.Contexto)) throw CrearFalloSql();
            sesion.Conexion = await AbrirAliasAcreditadoAsync(preparacion.Actor.AliasDocumental).ConfigureAwait(false);
            sesion.Transaccion = sesion.Conexion.BeginTransaction(IsolationLevel.ReadCommitted);
            var anterior = preparacion.Plan.Anterior;
            var actual = await _documentos.ResolverDocumentoInventarioAsync(anterior.NombreGabinete, anterior.IdDocumento,
                preparacion.Contexto.Radicado, sesion.Conexion, sesion.Transaccion, cancelacion).ConfigureAwait(false);
            if (actual.Inventario.IdRegistroProduccionDocumental != anterior.IdRegistroProduccionDocumental
                || actual.Columnas.ContainsKey("NOMBREAREA") != anterior.GabineteIncluyeNombreArea) return sesion;
            var asociaciones = await _expedientes.ResolverExpedientesDisponiblesAsync(actual, sesion.Conexion,
                sesion.Transaccion, cancelacion).ConfigureAwait(false);
            sesion.RecursosActuales = asociaciones;
            sesion.InventarioAcreditado = true;
            sesion.Evidencia = auditoria is null ? new() { Estado = EstadoEvidenciaAuditoriaTipologia.NoEncontrada } :
                await _auditorias.ConsultarEvidenciaAuditoriaTipologiaAsync(auditoria, sesion.Conexion, sesion.Transaccion, cancelacion).ConfigureAwait(false);
            var evidencia = sesion.Evidencia.Estado;
            if (evidencia is not (EstadoEvidenciaAuditoriaTipologia.Coincidente or EstadoEvidenciaAuditoriaTipologia.NoEncontrada)) return sesion;
            var confirmada = evidencia == EstadoEvidenciaAuditoriaTipologia.Coincidente;
            if (PreparadorTransaccionalTipologia.ProyectarClasificacionPersistida(actual.Documento) !=
                    (confirmada ? preparacion.Plan.GabineteDestino : anterior.Gabinete) ||
                PreparadorTransaccionalTipologia.ProyectarClasificacionPersistida(actual.Inventario) !=
                    (confirmada ? preparacion.Plan.InventarioDestino : anterior.Inventario) ||
                !CompararAsociacionesSql(preparacion.Expedientes, asociaciones, confirmada,
                    preparacion.Plan.InventarioDestino.DescripcionTipologia ?? string.Empty)) return sesion;
            sesion.Estado = confirmada ? EstadoConfirmacionSqlTipologia.Confirmada : EstadoConfirmacionSqlTipologia.NoConfirmada;
            return sesion;
        }
        catch (Exception causa)
        {
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "AcreditarResultadoSqlTipologia",
                causa, fallosSecundarios: sesion.CerrarConexionesSql());
        }
    }

    /// <summary>Obtiene recursos reales sin conservar bloqueos SQL mientras espera archivos.</summary>
    /// <param name="alias">Alias acreditado por configuración.</param>
    /// <param name="manifiesto">Candidato que nunca aporta autoridad sobre rutas.</param>
    /// <param name="cancelacion">Cancelación propagada.</param>
    /// <returns>Asociaciones reales; identidades/plan inválidos conservan pendiente.</returns>
    public async Task<IReadOnlyList<ExpedienteActualizacionTipologia>> ResolverRecursosRecuperacionAsync(string alias,
        ManifiestoRecuperacionTipologia manifiesto, CancellationToken cancelacion)
    {
        var preparacion = ReconstruirContextoRecuperacion(alias, manifiesto);
        var lectura = (SesionSqlTipologia)await AcreditarResultadoSqlAsync(preparacion, manifiesto.Auditoria, cancelacion).ConfigureAwait(false);
        try
        {
            if (!lectura.InventarioAcreditado || !lectura.RecursosActuales.Any(x => x.AplicaXml)) throw CrearFalloRecuperacion();
            return lectura.RecursosActuales;
        }
        catch (Exception causa)
        {
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "AcreditarRecuperacionSqlTipologia",
                causa, fallosSecundarios: lectura.CerrarConexionesSql());
        }
        finally { lectura.Dispose(); }
    }

    /// <summary>Comprueba auditoría y filas bajo una transacción nueva; un journal terminal contradictorio tampoco permite compensar.</summary>
    /// <param name="alias">Alias del servidor, nunca una redirección libre del archivo.</param>
    /// <param name="manifiesto">Preparación estructuralmente acreditada bajo exclusión propia.</param>
    /// <param name="cancelacion">Cancelación operativa.</param>
    /// <returns>Sesión bloqueada o fallo sin escrituras sobre XML/SQL.</returns>
    public async Task<IResultadoSqlActualizacionTipologia> AcreditarRecuperacionSqlAsync(string alias,
        ManifiestoRecuperacionTipologia manifiesto, CancellationToken cancelacion)
    {
        var preparacion = ReconstruirContextoRecuperacion(alias, manifiesto);
        var sesion = (SesionSqlTipologia)await AcreditarResultadoSqlAsync(preparacion, manifiesto.Auditoria, cancelacion).ConfigureAwait(false);
        try
        {
            if (sesion.Estado == EstadoConfirmacionSqlTipologia.Confirmada &&
                !ContrastarDetalleAuditoria(manifiesto, sesion.Evidencia?.ContenidoInterno)) sesion.Estado = EstadoConfirmacionSqlTipologia.Indeterminada;
            if (manifiesto.Estado == EstadoRegistroDurableTipologia.FinalizadaConfirmada && sesion.Estado != EstadoConfirmacionSqlTipologia.Confirmada ||
                manifiesto.Estado == EstadoRegistroDurableTipologia.FinalizadaNoConfirmada && sesion.Estado != EstadoConfirmacionSqlTipologia.NoConfirmada)
                sesion.Estado = EstadoConfirmacionSqlTipologia.Indeterminada;
            return sesion;
        }
        catch (Exception causa)
        {
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "AcreditarRecuperacionSqlTipologia",
                causa, fallosSecundarios: sesion.CerrarConexionesSql());
        }
    }

    /// <summary>Reconstruye solo identidades verificables; no usa usuarios/rutas del archivo para autorizar una nueva mutación.</summary>
    /// <param name="alias">Alias permitido del servidor.</param>
    /// <param name="manifiesto">Identidad y estado anterior/destino que serán contrastados contra SQL.</param>
    /// <returns>Contexto exclusivamente de comprobación, nunca ejecutado por el escritor.</returns>
    private static PreparacionTransaccionalTipologia ReconstruirContextoRecuperacion(string alias, ManifiestoRecuperacionTipologia manifiesto)
    {
        var identidad = manifiesto.Identidad;
        var estado = manifiesto.EstadoSql;
        if (!string.Equals(alias, identidad.AliasDocumental, StringComparison.OrdinalIgnoreCase) || estado is null ||
            identidad.IdOperacion == Guid.Empty || identidad.IdDocumento <= 0 || identidad.IdRegistroProduccionDocumental <= 0 ||
            identidad.UsuarioId <= 0 || identidad.Contexto is not ("WORKFLOW" or "RADICACION") ||
            estado.Plan.Anterior.IdDocumento != identidad.IdDocumento || estado.Plan.Anterior.IdRegistroProduccionDocumental != identidad.IdRegistroProduccionDocumental ||
            estado.Plan.Anterior.NombreGabinete != identidad.NombreGabinete || string.IsNullOrWhiteSpace(estado.Radicado) || estado.Radicado.Length > 60 ||
            !Enum.IsDefined(estado.Plan.Modo) || manifiesto.DescripcionTipologiaDestino != estado.Plan.InventarioDestino.DescripcionTipologia)
            throw CrearFalloRecuperacion();
        return new()
        {
            Actor = new() { AliasDocumental = alias, UsuarioGestionId = identidad.UsuarioId, Contexto = identidad.Contexto },
            Contexto = new() { NombreGabinete = identidad.NombreGabinete, Radicado = estado.Radicado, Contexto = identidad.Contexto },
            Plan = estado.Plan, Expedientes = estado.Expedientes,
            Auditoria = new() { IdOperacion = identidad.IdOperacion, UsuarioId = identidad.UsuarioId, Contexto = identidad.Contexto, Radicado = estado.Radicado }
        };
    }

    /// <summary>Exige que el payload SQL acreditado conserve el mismo plan y todos los índices anteriores del journal.</summary>
    /// <param name="manifiesto">Estado protegido que se pretende recuperar.</param>
    /// <param name="contenido">Payload de la fila de auditoría exacta, conservado solo en memoria.</param>
    /// <returns>True solo con contenido completo inequívoco; un encabezado coincidente no basta.</returns>
    private static bool ContrastarDetalleAuditoria(ManifiestoRecuperacionTipologia manifiesto, string? contenido)
    {
        if (string.IsNullOrWhiteSpace(contenido)) return false;
        using var json = JsonDocument.Parse(contenido, new JsonDocumentOptions { MaxDepth = 32 });
        ValidarPropiedadesAuditoriaUnicas(json.RootElement);
        var raiz = json.RootElement;
        var plan = manifiesto.EstadoSql!.Plan;
        var antes = raiz.GetProperty("Anterior");
        var nuevo = raiz.GetProperty("Nuevo");
        if (raiz.GetProperty("Modo").GetInt32() != (int)plan.Modo ||
            (raiz.GetProperty("IdRegla").ValueKind == JsonValueKind.Null ? (long?)null : raiz.GetProperty("IdRegla").GetInt64()) != plan.IdRegla ||
            raiz.GetProperty("CambiaXml").GetBoolean() != manifiesto.Archivos.Any(x => x.HashOriginal != x.HashNuevo) ||
            !CompararRepresentacionAuditoria(antes.GetProperty("Gabinete"), plan.Anterior.Gabinete) ||
            !CompararRepresentacionAuditoria(antes.GetProperty("Inventario"), plan.Anterior.Inventario) ||
            !CompararRepresentacionAuditoria(nuevo.GetProperty("Gabinete"), plan.GabineteDestino) ||
            !CompararRepresentacionAuditoria(nuevo.GetProperty("Inventario"), plan.InventarioDestino) ||
            nuevo.GetProperty("TipologiaIndice").GetString() != (plan.InventarioDestino.DescripcionTipologia ?? string.Empty)) return false;
        var indices = antes.GetProperty("Indices").EnumerateArray().ToArray();
        var esperados = manifiesto.EstadoSql.Expedientes.Where(x => x.Indice is not null).Select(x => x.Indice!).ToArray();
        if (indices.Length != esperados.Length || indices.Select(x => x.GetProperty("IdIndice").GetInt64()).Distinct().Count() != indices.Length) return false;
        foreach (var indice in indices)
        {
            var esperado = esperados.SingleOrDefault(x => x.IdIndice == indice.GetProperty("IdIndice").GetInt64());
            if (esperado is null || indice.GetProperty("IdExpediente").GetInt64() != esperado.IdExpediente ||
                indice.GetProperty("TipologiaDocumental").GetString() != esperado.TipologiaDocumental) return false;
        }
        return true;
    }

    /// <summary>Compara los ocho campos exactos sin tolerar omisiones ni normalizar valores.</summary>
    /// <param name="elemento">Clasificación guardada por el escritor en SQL.</param>
    /// <param name="esperada">Clasificación del journal que debe coincidir.</param>
    /// <returns>Igualdad estructural y de valores, independiente del orden de propiedades.</returns>
    private static bool CompararRepresentacionAuditoria(JsonElement elemento, ClasificacionActualizacionTipologia esperada) =>
        JsonNode.DeepEquals(JsonNode.Parse(elemento.GetRawText()), JsonSerializer.SerializeToNode(esperada));

    /// <summary>Rechaza propiedades repetidas a cualquier nivel antes de interpretar la auditoría.</summary>
    /// <param name="elemento">Árbol JSON acotado por el parser.</param>
    private static void ValidarPropiedadesAuditoriaUnicas(JsonElement elemento)
    {
        if (elemento.ValueKind == JsonValueKind.Object)
        {
            var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var propiedad in elemento.EnumerateObject())
            {
                if (!nombres.Add(propiedad.Name)) throw new JsonException("TIPDOC_AUDIT_DUPLICATE");
                ValidarPropiedadesAuditoriaUnicas(propiedad.Value);
            }
        }
        else if (elemento.ValueKind == JsonValueKind.Array)
            foreach (var hijo in elemento.EnumerateArray()) ValidarPropiedadesAuditoriaUnicas(hijo);
    }

    /// <summary>Conserva un rechazo de recuperación sin inventar causas del proveedor.</summary>
    /// <returns>Fallo seguro que impide completar/restaurar archivos.</returns>
    private static FalloActualizacionTipologiaException CrearFalloRecuperacion() =>
        new("TIPDOC-UPD-RECOVERY-PENDING", "recovery", "AcreditarRecuperacionSqlTipologia");

    /// <summary>Compara todas las asociaciones y sus valores, preservando identidad, rutas y distinción de índice ausente.</summary>
    /// <param name="anteriores">Conjunto acreditado antes de escribir.</param>
    /// <param name="actuales">Conjunto bloqueado en la comprobación nueva.</param>
    /// <param name="confirmada">Indica si debe encontrarse la tipología de destino en cada índice existente.</param>
    /// <param name="tipologiaDestino">Texto exacto que guarda el escritor, vacío para retirada.</param>
    /// <returns>True únicamente con conjunto idéntico y todos los textos esperados.</returns>
    internal static bool CompararAsociacionesSql(IReadOnlyList<ExpedienteActualizacionTipologia> anteriores,
        IReadOnlyList<ExpedienteActualizacionTipologia> actuales, bool confirmada, string tipologiaDestino)
    {
        if (anteriores.Count != actuales.Count || actuales.Select(x => x.IdExpediente).Distinct().Count() != actuales.Count) return false;
        foreach (var anterior in anteriores)
        {
            var actual = actuales.SingleOrDefault(x => x.IdExpediente == anterior.IdExpediente);
            if (actual is null || anterior.TieneVinculoDirecto != actual.TieneVinculoDirecto || anterior.AplicaXml != actual.AplicaXml ||
                !SesionRegistroDurableTipologia.ComparadorRutas.Equals(anterior.RutaXml, actual.RutaXml) ||
                (anterior.Indice is null) != (actual.Indice is null)) return false;
            if (anterior.Indice is { } indice && (actual.Indice!.IdIndice != indice.IdIndice || actual.Indice.IdInventario != indice.IdInventario ||
                actual.Indice.IdExpediente != indice.IdExpediente || actual.Indice.TipologiaDocumental !=
                (confirmada ? tipologiaDestino : indice.TipologiaDocumental))) return false;
        }
        return true;
    }

    /// <summary>Rechaza aliases no configurados en lugar de caer en la conexión por defecto.</summary>
    /// <param name="alias">Alias acreditado por el principal o por la operación retenida en servidor.</param>
    /// <returns>Conexión abierta de la fábrica existente.</returns>
    private async Task<IDbConnection> AbrirAliasAcreditadoAsync(string alias)
    {
        if (string.IsNullOrWhiteSpace(alias) || !_conexiones.GetAvailableAliases().Contains(alias, StringComparer.OrdinalIgnoreCase)) throw CrearFalloSql();
        return await _conexiones.GetOpenConnectionAsync(alias).ConfigureAwait(false);
    }

    /// <summary>Genera un rechazo controlado sin incorporar alias, SQL o cadenas de conexión.</summary>
    /// <returns>Fallo propio para la frontera de diagnóstico.</returns>
    private static FalloActualizacionTipologiaException CrearFalloSql() =>
        new("TIPDOC-UPD-CONFIGURATION-INVALID", "persistence", "CoordinarActualizacionTipologia");

    /// <summary>Retiene handles concretos sin dejarlos escapar a HTTP; cada cierre se intenta aunque falle otro.</summary>
    private sealed class SesionSqlTipologia : ITrabajoSqlActualizacionTipologia, IResultadoSqlActualizacionTipologia
    {
        private readonly IEscrituraActualizacionTipologiaRepository _escritura;
        private bool _cerrada;
        internal IDbConnection? Conexion { get; set; }
        internal IDbTransaction? Transaccion { get; set; }
        internal IDbConnection? ConexionWorkflow { get; set; }
        internal IDbTransaction? TransaccionWorkflow { get; set; }
        public PreparacionTransaccionalTipologia Preparacion { get; internal set; } = new();
        public EstadoConfirmacionSqlTipologia Estado { get; internal set; }
        internal EvidenciaAuditoriaTipologia? Evidencia { get; set; }
        internal IReadOnlyList<ExpedienteActualizacionTipologia> RecursosActuales { get; set; } = [];
        internal bool InventarioAcreditado { get; set; }

        /// <summary>Retiene el escritor que usará exclusivamente las conexiones de esta sesión.</summary>
        /// <param name="escritura">Escritor de tipologías sin decisión transaccional.</param>
        internal SesionSqlTipologia(IEscrituraActualizacionTipologiaRepository escritura) { _escritura = escritura; }

        /// <summary>Aplica únicamente el plan acreditado bajo esta transacción.</summary>
        /// <param name="cambiaXml">Cambio acreditado por hashes/representación.</param>
        /// <param name="cancelacion">Cancelación previa a commit.</param>
        /// <returns>Referencia no confirmada o ausencia de cambio.</returns>
        public Task<ResultadoEscrituraTipologia> AplicarCambiosSqlAsync(bool cambiaXml, CancellationToken cancelacion) =>
            _escritura.AplicarCambiosTipologiaAsync(Preparacion.Plan, Preparacion.Expedientes, Preparacion.Auditoria,
                cambiaXml, Conexion!, Transaccion!, cancelacion);

        /// <summary>Solicita commit documental; si falla, su resultado permanece incierto hasta la comprobación nueva.</summary>
        public void ConfirmarCambiosSql() => Transaccion!.Commit();

        /// <summary>Solicita rollback sin inferir éxito cuando el proveedor devuelve error.</summary>
        public void RevertirCambiosSql() => Transaccion!.Rollback();

        /// <summary>Cierra todas las conexiones/transacciones y conserva cada fallo privado de liberación.</summary>
        /// <returns>Fallos secundarios; vacío también en una segunda llamada ya cerrada.</returns>
        public IReadOnlyList<Exception> CerrarConexionesSql()
        {
            if (_cerrada) return [];
            _cerrada = true;
            var fallos = new List<Exception>();
            foreach (var recurso in new IDisposable?[] { Transaccion, Conexion, TransaccionWorkflow, ConexionWorkflow }.Distinct())
            {
                try { recurso?.Dispose(); }
                catch (Exception causa) { fallos.Add(causa); }
            }
            return fallos;
        }

        /// <summary>Libera handles y conserva fallos de cierre en una excepción tipada.</summary>
        /// <remarks>Nombre impuesto por System.IDisposable.Dispose; excepción LEG-07.</remarks>
        public void Dispose()
        {
            var fallos = CerrarConexionesSql();
            if (fallos.Count != 0) throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RECOVERY-PENDING", "recovery",
                "CoordinarActualizacionTipologia", fallosSecundarios: fallos);
        }
    }
}
