using System.Data;
using MiApp.DTOs.DTOs.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Models.Models.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Repository.Repositorio.GestorDocumental.TipologiasDocumentales.Actualizacion;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;
using MiApp.Services.Service.Seguridad.Autorizacion.Permisos;

namespace MiApp.Services.Service.GestorDocumental.TipologiasDocumentales.Actualizacion;

/// <summary>Acredita capacidades JWT y acceso al documento antes de preparar una mutación de tipología.</summary>
public interface IAutorizacionActualizacionTipologiaService
{
    /// <summary>Obtiene la identidad y aliases del principal que debe usar el coordinador para abrir conexiones.</summary>
    /// <param name="contexto">WORKFLOW o RADICACION explícitos de la operación.</param>
    /// <returns>Actor autenticado con capacidad exclusiva del módulo solicitado.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Capacidad o claims requeridos insuficientes.</exception>
    ActorActualizacionTipologia ResolverActorAutorizado(string contexto);

    /// <summary>Acredita contexto y relación del documento conservando los bloqueos de las transacciones recibidas.</summary>
    /// <param name="solicitud">Referencias validadas del contrato nuevo; los hints se contrastan contra servidor.</param>
    /// <param name="idDocumento">Documento positivo dentro del gabinete canónico.</param>
    /// <param name="conexionDocumental">Conexión abierta al alias obtenido del actor.</param>
    /// <param name="transaccionDocumental">Transacción documental recibida.</param>
    /// <param name="conexionWorkflow">Conexión al alias Workflow del actor, requerida solo para WORKFLOW.</param>
    /// <param name="transaccionWorkflow">Transacción Workflow recibida, requerida solo para WORKFLOW.</param>
    /// <param name="cancelacion">Cancelación propagada a los lectores.</param>
    /// <returns>Actor/contexto canónicos y documento/inventario existentes; no acredita aún firmas/expedientes.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Acceso, referencias o existencia documental no acreditados.</exception>
    Task<DocumentoAutorizadoTipologia> AutorizarDocumentoAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud, long idDocumento,
        IDbConnection conexionDocumental, IDbTransaction transaccionDocumental, IDbConnection? conexionWorkflow,
        IDbTransaction? transaccionWorkflow, CancellationToken cancelacion);
}

/// <summary>Usa el consumidor JWT existente; no agrega propiedades a ISesion ni delega autoridad al catálogo público.</summary>
public sealed class AutorizacionActualizacionTipologiaService : IAutorizacionActualizacionTipologiaService
{
    private readonly ICurrentUserService _usuario;
    private readonly IContextoActualizacionTipologiaRepository _contextos;
    private readonly IDocumentoInventarioTipologiaRepository _documentos;

    /// <summary>Recibe identidad JWT y lectores de contexto/documento con responsabilidades independientes.</summary>
    /// <param name="usuario">Consumidor existente de claims autenticados.</param>
    /// <param name="contextos">Lector de relaciones de acceso por módulo.</param>
    /// <param name="documentos">Lector de gabinete/documento/inventario canónicos.</param>
    public AutorizacionActualizacionTipologiaService(ICurrentUserService usuario,
        IContextoActualizacionTipologiaRepository contextos, IDocumentoInventarioTipologiaRepository documentos)
    { _usuario = usuario; _contextos = contextos; _documentos = documentos; }

    /// <summary>Exige capacidad e identidades del módulo sin usar datos del cuerpo como credenciales.</summary>
    /// <param name="contexto">Contexto explícito normalizado.</param>
    /// <returns>Actor y aliases del principal autenticado.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">Faltan capacidad o claims positivos del módulo.</exception>
    public ActorActualizacionTipologia ResolverActorAutorizado(string contexto)
    {
        var permiso = contexto switch
        {
            "WORKFLOW" => DocuArchiPermissionsWF.CAMBIAR_TIPOLOGIA_DOCUMENTAL,
            "RADICACION" => DocuArchiPermissionsRA.CAMBIAR_TIPOLOGIA_DOCUMENTAL,
            _ => throw CrearRechazo("TIPDOC-UPD-REQUEST-INVALID")
        };
        var alias = _usuario.GetClaimValue("defaulalias")?.Trim();
        var aliasWorkflow = contexto == "WORKFLOW" ? _usuario.GetClaimValue("defaulaliaswf")?.Trim() : null;
        var claimUsuario = contexto == "WORKFLOW" ? "IdUsuarioWorkflow" : "IdUsuarioRadicador";
        if (!_usuario.HasPermission(permiso) || _usuario.UsuarioIdInt <= 0 || string.IsNullOrWhiteSpace(alias)
            || !int.TryParse(_usuario.GetClaimValue(claimUsuario), out var usuarioModulo) || usuarioModulo <= 0
            || (contexto == "WORKFLOW" && string.IsNullOrWhiteSpace(aliasWorkflow))) throw CrearRechazo("TIPDOC-UPD-ACCESS-DENIED");
        return new() { Contexto = contexto, UsuarioGestionId = _usuario.UsuarioIdInt, UsuarioModuloId = usuarioModulo,
            AliasDocumental = alias, AliasWorkflow = aliasWorkflow };
    }

    /// <summary>Contrasta hints y acredita la relación ENLASE del documento con el radicado autorizado.</summary>
    /// <param name="solicitud">Petición normalizada del endpoint nuevo.</param>
    /// <param name="idDocumento">Documento que se pretende modificar.</param>
    /// <param name="conexionDocumental">Conexión documental del actor.</param>
    /// <param name="transaccionDocumental">Transacción documental activa.</param>
    /// <param name="conexionWorkflow">Conexión Workflow del actor o null para RA.</param>
    /// <param name="transaccionWorkflow">Transacción Workflow activa o null para RA.</param>
    /// <param name="cancelacion">Cancelación comprobada.</param>
    /// <returns>Contexto y existencia acreditados, sin ejecutar escrituras.</returns>
    /// <exception cref="FalloActualizacionTipologiaException">No se acredita acceso o las referencias contradicen al servidor.</exception>
    /// <exception cref="OperationCanceledException">Cancelación propagada.</exception>
    public async Task<DocumentoAutorizadoTipologia> AutorizarDocumentoAsync(ActualizarTipologiaWorkflowRadicacionRequestDto solicitud, long idDocumento,
        IDbConnection conexionDocumental, IDbTransaction transaccionDocumental, IDbConnection? conexionWorkflow,
        IDbTransaction? transaccionWorkflow, CancellationToken cancelacion)
    {
        try
        {
            cancelacion.ThrowIfCancellationRequested();
            if (solicitud is null || idDocumento <= 0 || string.IsNullOrWhiteSpace(solicitud.NombreGabinete))
                throw CrearRechazo("TIPDOC-UPD-REQUEST-INVALID");
            var actor = ResolverActorAutorizado(solicitud.Contexto);
            ContextoAutorizadoTipologia contexto;
            if (actor.Contexto == "WORKFLOW")
            {
                if (solicitud.IdTareaWf is not > 0 || solicitud.IdRutaWf is <= 0 || solicitud.Tipo is not null)
                    throw CrearRechazo("TIPDOC-UPD-REQUEST-INVALID");
                if (conexionWorkflow is null || transaccionWorkflow is null) throw CrearRechazo("TIPDOC-UPD-ACCESS-DENIED");
                contexto = await _contextos.ResolverContextoWorkflowAsync(actor, solicitud.IdTareaWf.Value, conexionDocumental,
                    transaccionDocumental, conexionWorkflow, transaccionWorkflow, cancelacion).ConfigureAwait(false);
                if (contexto.IdTareaWorkflow != solicitud.IdTareaWf || contexto.IdRutaWorkflow is not > 0
                    || (solicitud.IdRutaWf.HasValue && solicitud.IdRutaWf != contexto.IdRutaWorkflow))
                    throw CrearRechazo("TIPDOC-UPD-CONTEXT-MISMATCH");
            }
            else
            {
                if (solicitud.IdTareaWf.HasValue || solicitud.IdRutaWf.HasValue || string.IsNullOrWhiteSpace(solicitud.Radicado))
                    throw CrearRechazo("TIPDOC-UPD-REQUEST-INVALID");
                contexto = await _contextos.ResolverContextoRadicacionAsync(actor, solicitud.Radicado, solicitud.Tipo,
                    conexionDocumental, transaccionDocumental, cancelacion).ConfigureAwait(false);
            }
            if (contexto.Contexto != actor.Contexto || contexto.IdTramite <= 0 || string.IsNullOrWhiteSpace(contexto.Radicado)
                || string.IsNullOrWhiteSpace(contexto.NombreGabinete)) throw CrearRechazo("TIPDOC-UPD-CONFIGURATION-INVALID");
            if (!string.Equals(solicitud.NombreGabinete, contexto.NombreGabinete, StringComparison.OrdinalIgnoreCase)
                || (!string.IsNullOrWhiteSpace(solicitud.Radicado) && !string.Equals(solicitud.Radicado.Trim(), contexto.Radicado, StringComparison.OrdinalIgnoreCase)))
                throw CrearRechazo("TIPDOC-UPD-CONTEXT-MISMATCH");
            var documento = await _documentos.ResolverDocumentoInventarioAsync(contexto.NombreGabinete, idDocumento, contexto.Radicado,
                conexionDocumental, transaccionDocumental, cancelacion).ConfigureAwait(false);
            return new() { Actor = actor, Contexto = contexto, Documento = documento };
        }
        catch (OperationCanceledException) { throw; }
        catch (FalloActualizacionTipologiaException) { throw; }
        catch (Exception causa)
        {
            throw new FalloActualizacionTipologiaException("TIPDOC-UPD-RESTRICTION-CHECK-FAILED", "context", "AutorizarActualizacionTipologia", causa);
        }
    }

    /// <summary>Genera rechazos controlados sin revelar identidades o relaciones documentales.</summary>
    /// <param name="codigo">Código fijo del contrato de actualización.</param>
    /// <returns>Fallo funcional interno para la frontera HTTP nueva.</returns>
    private static FalloActualizacionTipologiaException CrearRechazo(string codigo) => new(codigo, "auth", "AutorizarActualizacionTipologia");
}
