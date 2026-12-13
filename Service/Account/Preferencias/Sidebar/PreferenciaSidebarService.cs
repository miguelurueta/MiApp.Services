using System.Diagnostics;
using System.Security.Claims;
using AutoMapper;
using MiApp.DTOs.DTOs.Account.Preferencias.Sidebar;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Account.Preferencias.Sidebar;
using MiApp.Repository.Repositorio.Account.Preferencias.Sidebar;

namespace MiApp.Services.Service.Account.Preferencias.Sidebar;

/// <summary>Casos de uso de consulta y guardado de preferencias propias.</summary>
public interface IPreferenciaSidebarService
{
    /// <summary>Consulta defaults únicamente cuando un propietario acreditado carece de fila.</summary>
    /// <param name="principal">Principal autenticado de la petición.</param>
    /// <param name="requestId">Identificador seguro generado en la frontera HTTP.</param>
    /// <param name="cancelacion">Cancelación propagada al resolver identidad y consultar.</param>
    /// <returns>Sobre de preferencia persistida, defaults por ausencia o error funcional/técnico.</returns>
    Task<AppResponses<PreferenciaSidebarRespuesta?>> ConsultarPreferenciaSidebarAsync(ClaimsPrincipal principal, string requestId, CancellationToken cancelacion);

    /// <summary>Valida el par completo y delega la decisión de revisión al protocolo transaccional.</summary>
    /// <param name="principal">Principal autenticado de la petición.</param>
    /// <param name="solicitud">Par y revisión recibidos con binding estricto.</param>
    /// <param name="requestId">Identificador seguro generado en la frontera HTTP.</param>
    /// <param name="cancelacion">Cancelación propagada a las dependencias.</param>
    /// <returns>Estado confirmado del par, conflicto o error controlado sin reintentos automáticos.</returns>
    Task<AppResponses<PreferenciaSidebarRespuesta?>> GuardarPreferenciaSidebarAsync(ClaimsPrincipal principal,
        GuardarPreferenciaSidebarSolicitud solicitud, string requestId, CancellationToken cancelacion);
}

/// <summary>Catálogos exactos, autorización propia y traducción de resultados sin exponer errores del proveedor.</summary>
public sealed class PreferenciaSidebarService : IPreferenciaSidebarService
{
    private static readonly HashSet<string> Colores = new(StringComparer.Ordinal) { "blue", "violet", "lightBlue", "sky", "white", "gray" };
    private static readonly HashSet<string> Patrones = new(StringComparer.Ordinal) { "none", "school", "technology", "documents", "geometry", "nature" };
    private readonly IPropietarioSidebarService _propietarios;
    private readonly IPreferenciaSidebarRepository _preferencias;
    private readonly IMapper _mapper;
    private readonly PreferenciaSidebarErrorResponseFactory _errores;

    /// <summary>Recibe resolución de propietario, persistencia y proyección propias del caso de uso.</summary>
    /// <param name="propietarios">Acreditación de identidad y ámbito.</param>
    /// <param name="preferencias">Persistencia mediante los motores existentes.</param>
    /// <param name="mapper">Mapeador de los cuatro campos públicos.</param>
    /// <param name="errores">Fábrica que sanitiza y correlaciona errores con logs.</param>
    public PreferenciaSidebarService(IPropietarioSidebarService propietarios, IPreferenciaSidebarRepository preferencias,
        IMapper mapper, PreferenciaSidebarErrorResponseFactory errores)
    {
        _propietarios = propietarios; _preferencias = preferencias; _mapper = mapper; _errores = errores;
    }

    /// <summary>Devuelve defaults solo por ausencia real; un fallo de identidad o consulta permanece como error.</summary>
    /// <param name="principal">Principal acreditado por JWT.</param>
    /// <param name="requestId">Correlación de servidor.</param>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Sobre con contrato explícito y sin datos internos del propietario.</returns>
    public Task<AppResponses<PreferenciaSidebarRespuesta?>> ConsultarPreferenciaSidebarAsync(ClaimsPrincipal principal, string requestId,
        CancellationToken cancelacion) => EjecutarOperacionSidebarAsync(principal, requestId, OperacionSidebar.ConsultarPreferencia,
            propietario => _preferencias.ConsultarPreferenciaSidebarAsync(propietario.UsuarioGestionId, propietario.AliasGestion, cancelacion), true, cancelacion);

    /// <summary>Rechaza códigos desconocidos y traduce el resultado confirmado sin alterar revisiones del cliente.</summary>
    /// <param name="principal">Principal acreditado por JWT.</param>
    /// <param name="solicitud">Par completo y revisión no negativa.</param>
    /// <param name="requestId">Correlación de servidor.</param>
    /// <param name="cancelacion">Cancelación de la petición.</param>
    /// <returns>Sobre confirmado o error de validación, autorización, conflicto o dependencia.</returns>
    public Task<AppResponses<PreferenciaSidebarRespuesta?>> GuardarPreferenciaSidebarAsync(ClaimsPrincipal principal,
        GuardarPreferenciaSidebarSolicitud solicitud, string requestId, CancellationToken cancelacion) =>
        EjecutarOperacionSidebarAsync(principal, requestId, OperacionSidebar.GuardarPreferencia,
            propietario => GuardarParSidebarAcreditadoAsync(propietario, solicitud, cancelacion),
            solicitud is not null && Colores.Contains(solicitud.SidebarColor) && Patrones.Contains(solicitud.SidebarPattern)
                && solicitud.ExpectedRevision >= 0, cancelacion);

    /// <summary>Centraliza acreditación, proyección pública y conservación de fallos sin capturar texto crudo.</summary>
    /// <param name="principal">Principal de la petición.</param>
    /// <param name="requestId">Correlación segura de servidor.</param>
    /// <param name="operacion">Lectura o guardado previstos.</param>
    /// <param name="accion">Operación que solo recibe al propietario después de acreditarlo.</param>
    /// <param name="solicitudValida">Resultado de validación de catálogo, nunca un permiso.</param>
    /// <param name="cancelacion">Cancelación propagada.</param>
    /// <returns>Respuesta pública con correlación estable y estado efectivo deducible del catálogo.</returns>
    private async Task<AppResponses<PreferenciaSidebarRespuesta?>> EjecutarOperacionSidebarAsync(ClaimsPrincipal principal, string requestId,
        OperacionSidebar operacion, Func<PropietarioSidebar, Task<PreferenciaSidebar?>> accion, bool solicitudValida, CancellationToken cancelacion)
    {
        var reloj = Stopwatch.StartNew();
        uint? usuarioId = null;
        var etapa = OperacionSidebar.ResolverPropietario;
        requestId = PreferenciaSidebarErrorResponseFactory.ObtenerCorrelacionSidebarSegura(requestId);
        try
        {
            if (principal.Identity?.IsAuthenticated != true)
                return _errores.CrearRespuestaErrorSidebar("SIDEBAR_PREFERENCE_UNAUTHORIZED", requestId, OperacionSidebar.Autenticar, reloj.ElapsedMilliseconds);
            if (!solicitudValida)
                return _errores.CrearRespuestaErrorSidebar("SIDEBAR_PREFERENCE_INVALID", requestId, OperacionSidebar.ValidarSolicitud, reloj.ElapsedMilliseconds);
            var propietario = await _propietarios.ResolverPropietarioSidebarAsync(principal, cancelacion);
            if (propietario is null)
                return _errores.CrearRespuestaErrorSidebar("SIDEBAR_PREFERENCE_FORBIDDEN", requestId, etapa, reloj.ElapsedMilliseconds);
            usuarioId = propietario.UsuarioGestionId;
            etapa = operacion;
            var persistida = await accion(propietario);
            var respuesta = persistida is null ? new PreferenciaSidebarRespuesta() : _mapper.Map<PreferenciaSidebarRespuesta>(persistida);
            return new() { success = true, message = "OK", data = respuesta,
                errors = [], meta = new() { RequestId = requestId, Status = "success" } };
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested) { throw; }
        catch (RechazoPreferenciaSidebarException rechazo)
        {
            return _errores.CrearRespuestaErrorSidebar(rechazo.Codigo, requestId, etapa, reloj.ElapsedMilliseconds,
                usuarioId: usuarioId, limiteRevision: rechazo.LimiteRevision);
        }
        catch (Exception causa)
        {
            return _errores.CrearRespuestaErrorSidebar(null, requestId, etapa, reloj.ElapsedMilliseconds, causa, usuarioId);
        }
    }

    /// <summary>Exige un estado de guardado reconocido y una fila positiva en los resultados exitosos.</summary>
    /// <param name="propietario">Propietario y destino ya acreditados.</param>
    /// <param name="solicitud">Par permitido y revisión observada por el cliente.</param>
    /// <param name="cancelacion">Cancelación propagada al protocolo transaccional.</param>
    /// <returns>Fila confirmada; rechazos se traducen mediante una excepción funcional sin datos del proveedor.</returns>
    private async Task<PreferenciaSidebar?> GuardarParSidebarAcreditadoAsync(PropietarioSidebar propietario,
        GuardarPreferenciaSidebarSolicitud solicitud, CancellationToken cancelacion)
    {
        var resultado = await _preferencias.GuardarPreferenciaSidebarAsync(propietario.UsuarioGestionId, propietario.EmpresaId,
            propietario.AliasGestion, solicitud.SidebarColor, solicitud.SidebarPattern, solicitud.ExpectedRevision, cancelacion);
        return resultado.Estado switch
        {
            EstadoGuardadoSidebar.Guardado when resultado.Preferencia is { Revision: > 0 } => resultado.Preferencia,
            EstadoGuardadoSidebar.RevisionEnConflicto => throw new RechazoPreferenciaSidebarException("SIDEBAR_PREFERENCE_CONFLICT", false),
            EstadoGuardadoSidebar.LimiteDeRevision => throw new RechazoPreferenciaSidebarException("SIDEBAR_PREFERENCE_CONFLICT", true),
            EstadoGuardadoSidebar.PropietarioNoVigente => throw new RechazoPreferenciaSidebarException("SIDEBAR_PREFERENCE_FORBIDDEN", false),
            _ => throw new InvalidOperationException("PERSISTENCE_RESULT_NOT_ACCREDITED")
        };
    }
}

/// <summary>Rechazo funcional interno que no contiene SQL ni mensajes del proveedor.</summary>
internal sealed class RechazoPreferenciaSidebarException : Exception
{
    public string Codigo { get; }
    public bool LimiteRevision { get; }

    /// <summary>Transporta un motivo conocido sin confundirlo con una indisponibilidad técnica.</summary>
    /// <param name="codigo">Código público conocido de conflicto o acceso.</param>
    /// <param name="limiteRevision">Se comprobó agotamiento de la revisión persistida.</param>
    internal RechazoPreferenciaSidebarException(string codigo, bool limiteRevision)
    {
        Codigo = codigo; LimiteRevision = limiteRevision;
    }
}
