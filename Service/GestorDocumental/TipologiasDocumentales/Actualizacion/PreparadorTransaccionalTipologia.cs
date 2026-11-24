using System.Data;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Acredita todos los controles de dominio sobre las conexiones que conservará el coordinador.</summary>
public interface IPreparadorTransaccionalTipologia
{
    /// <summary>Relee acceso, registros, firmas, expedientes y regla/política; conserva sus bloqueos hasta resolver SQL/XML.</summary>
    /// <param name="solicitud">Petición del contrato WF/RA ya validada por su converter.</param>
    /// <param name="idDocumento">Documento solicitado dentro del contexto canónico.</param>
    /// <param name="idOperacion">GUID generado por el coordinador, independiente de RequestId.</param>
    /// <param name="conexion">Conexión documental abierta.</param>
    /// <param name="transaccion">Transacción documental activa.</param>
    /// <param name="conexionWorkflow">Conexión Workflow cuando aplica.</param>
    /// <param name="transaccionWorkflow">Transacción que conserva los bloqueos de autorización Workflow.</param>
    /// <param name="cancelacion">Cancelación previa a mutaciones.</param>
    /// <returns>Plan, asociaciones y auditoría acreditados, sin ejecutar escrituras ni commit.</returns>
    Task<PreparacionTransaccionalTipologia> AcreditarPlanTransaccionalAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, Guid idOperacion, IDbConnection conexion, IDbTransaction transaccion,
        IDbConnection? conexionWorkflow, IDbTransaction? transaccionWorkflow, CancellationToken cancelacion);
}

/// <summary>Compone lectores ya implementados; no cambia la selección del catálogo ni incorpora documentos.</summary>
public sealed class PreparadorTransaccionalTipologia : IPreparadorTransaccionalTipologia
{
    private readonly IAutorizacionActualizacionTipologiaService _autorizacion;
    private readonly IRestriccionesFirmaTipologiaRepository _firmas;
    private readonly IExpedienteActualizacionTipologiaRepository _expedientes;
    private readonly IReglaActualizacionTipologiaRepository _reglas;
    private readonly IPoliticaRetiradaTipologiaRepository _politicas;
    private readonly IUnicidadActualizacionTipologiaRepository _unicidad;
    private readonly IPlanificadorMutacionTipologiaDocumental _planificador;
    private readonly ICurrentUserService _usuario;

    /// <summary>Recibe componentes propios y el consumidor de identidad JWT existente.</summary>
    /// <param name="autorizacion">Acredita capacidad, contexto y documento/inventario.</param>
    /// <param name="firmas">Comprueba firmas actuales.</param>
    /// <param name="expedientes">Resuelve todas las asociaciones; lista vacía es válida.</param>
    /// <param name="reglas">Resuelve la regla única del trámite/dirección.</param>
    /// <param name="politicas">Acredita si se permite retirada.</param>
    /// <param name="unicidad">Comprueba UNICO excluyendo el documento actual.</param>
    /// <param name="planificador">Prepara exclusivamente los deltas permitidos.</param>
    /// <param name="usuario">Obtiene el login acreditado para auditoría, nunca del cuerpo HTTP.</param>
    public PreparadorTransaccionalTipologia(IAutorizacionActualizacionTipologiaService autorizacion,
        IRestriccionesFirmaTipologiaRepository firmas, IExpedienteActualizacionTipologiaRepository expedientes,
        IReglaActualizacionTipologiaRepository reglas, IPoliticaRetiradaTipologiaRepository politicas,
        IUnicidadActualizacionTipologiaRepository unicidad, IPlanificadorMutacionTipologiaDocumental planificador,
        ICurrentUserService usuario)
    { _autorizacion = autorizacion; _firmas = firmas; _expedientes = expedientes; _reglas = reglas; _politicas = politicas;
      _unicidad = unicidad; _planificador = planificador; _usuario = usuario; }

    /// <summary>Acredita controles también para un posible no-op, conservando separadamente la clasificación de cada registro.</summary>
    /// <param name="solicitud">Contrato normalizado de WF/RA.</param>
    /// <param name="idDocumento">Identidad positiva del documento.</param>
    /// <param name="idOperacion">GUID servidor para las auditorías.</param>
    /// <param name="conexion">Conexión documental del coordinador.</param>
    /// <param name="transaccion">Transacción documental recibida.</param>
    /// <param name="conexionWorkflow">Conexión Workflow o null en RA.</param>
    /// <param name="transaccionWorkflow">Transacción Workflow o null en RA.</param>
    /// <param name="cancelacion">Cancelación propagada a cada componente.</param>
    /// <returns>Preparación sin mutaciones; cualquier rechazo conserva su causa y bloquea la escritura.</returns>
    public async Task<PreparacionTransaccionalTipologia> AcreditarPlanTransaccionalAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud,
        long idDocumento, Guid idOperacion, IDbConnection conexion, IDbTransaction transaccion,
        IDbConnection? conexionWorkflow, IDbTransaction? transaccionWorkflow, CancellationToken cancelacion)
    {
        if (idOperacion == Guid.Empty || solicitud.IdTipologiaDocumental is <= 0)
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-REQUEST-INVALID", "planning", "AcreditarPlanTransaccionalTipologia");
        var autorizado = await _autorizacion.AutorizarDocumentoAsync(solicitud, idDocumento, conexion, transaccion,
            conexionWorkflow, transaccionWorkflow, cancelacion).ConfigureAwait(false);
        await _firmas.ComprobarDocumentoSinFirmasAsync(autorizado.Documento, conexion, transaccion, cancelacion).ConfigureAwait(false);
        var expedientes = await _expedientes.ResolverExpedientesDisponiblesAsync(autorizado.Documento, conexion, transaccion, cancelacion).ConfigureAwait(false);
        var anterior = new EstadoDocumentoActualizacionTipologia
        {
            IdDocumento = autorizado.Documento.Documento.IdDocumento,
            IdRegistroProduccionDocumental = autorizado.Documento.Inventario.IdRegistroProduccionDocumental,
            NombreGabinete = autorizado.Documento.NombreGabinete,
            GabineteIncluyeNombreArea = autorizado.Documento.Columnas.ContainsKey("NOMBREAREA"),
            Gabinete = ProyectarClasificacionPersistida(autorizado.Documento.Documento),
            Inventario = ProyectarClasificacionPersistida(autorizado.Documento.Inventario)
        };
        PlanMutacionTipologiaDocumental plan;
        if (solicitud.IdTipologiaDocumental is { } idTipologia)
        {
            var regla = await _reglas.ResolverReglaTipologiaAsync(autorizado.Contexto.IdTramite, autorizado.Contexto.EsEntrante,
                idTipologia, conexion, transaccion, cancelacion).ConfigureAwait(false);
            await _unicidad.ComprobarUnicidadTipologiaAsync(autorizado.Documento, regla, autorizado.Contexto.Radicado,
                conexion, transaccion, cancelacion).ConfigureAwait(false);
            plan = _planificador.PrepararAsignacionWorkflowRadicacion(anterior, regla);
        }
        else
        {
            var exige = await _politicas.ConsultarExigenciaTipologiaAsync(autorizado.Contexto.IdTramite,
                autorizado.Contexto.EsEntrante, conexion, transaccion, cancelacion).ConfigureAwait(false);
            plan = _planificador.PrepararRetiradaTipologia(anterior, exige);
        }
        cancelacion.ThrowIfCancellationRequested();
        return new()
        {
            Actor = autorizado.Actor, Contexto = autorizado.Contexto, Plan = plan, Expedientes = expedientes,
            Auditoria = new ContextoAuditoriaTipologia
            {
                IdOperacion = idOperacion, UsuarioId = autorizado.Actor.UsuarioGestionId,
                LoginUsuario = _usuario.ResolveLoginOrThrow(), Contexto = autorizado.Contexto.Contexto,
                Radicado = autorizado.Contexto.Radicado, IdTareaWorkflow = autorizado.Contexto.IdTareaWorkflow ?? 0,
                IdRutaWorkflow = autorizado.Contexto.IdRutaWorkflow ?? 0, FechaOperacion = DateTime.Now
            }
        };
    }

    /// <summary>Proyecta ocho valores sin normalizar nombres, null ni espacios, para contrastar SQL antes/después.</summary>
    /// <param name="fila">Fila real de gabinete o inventario.</param>
    /// <returns>Clasificación comparable sin pérdida de datos.</returns>
    internal static ClasificacionActualizacionTipologia ProyectarClasificacionPersistida(ClasificacionPersistidaTipologiaRow fila) => new()
    {
        IdArea = fila.IdArea, NombreArea = fila.NombreArea, IdSerie = fila.IdSerie, NombreSerie = fila.NombreSerie,
        IdSubSerie = fila.IdSubSerie, NombreSubSerie = fila.NombreSubSerie,
        IdTipologiaDocumental = fila.IdTipologiaDocumental, DescripcionTipologia = fila.DescripcionTipologia
    };
}
