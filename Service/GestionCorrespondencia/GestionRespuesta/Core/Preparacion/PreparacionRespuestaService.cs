using System.Diagnostics;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.Repository.Repositorio.DataAccess;
using MiApp.Repository.Repositorio.GestionCorrespondencia.Firmas;
using MiApp.Repository.Repositorio.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;
using MiApp.Repository.Repositorio.GestionCorrespondencia.PlantillaValidacion.SolicitaCorreoElectronicoRemitente;
using MiApp.Repository.Repositorio.GestionCorrespondencia.TiposRespuesta;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;

/// <summary>Identifica al actor autenticado sin aceptar un destinatario seleccionado por el cliente.</summary>
/// <param name="UsuarioId">Identificador del usuario de Gestión resuelto desde claims.</param>
/// <param name="EmpresaId">Empresa del actor autenticado.</param>
/// <param name="Alias">Alias de datos Gestión resuelto por el servidor.</param>
/// <param name="GestionRespuesta">Permiso efectivo para gestionar respuesta.</param>
public sealed record ActorPreparacion(int UsuarioId, int EmpresaId, string Alias, bool GestionRespuesta)
{
    public string AliasWorkflow { get; init; } = "";
}

public interface IPreparacionRespuestaService
{
    /// <summary>Consulta la preparación del responsable con identidad, permiso y asignación vigente; no escribe ni envía.</summary>
    /// <param name="respuestaId">Identificador de respuesta cuya responsabilidad se verifica.</param>
    /// <param name="tareaId">Tarea que debe pertenecer al contexto autorizado.</param>
    /// <param name="actor">Identidad, empresa, permiso y alias resueltos por el servidor.</param>
    /// <param name="requestId">Correlación HTTP del host.</param>
    /// <param name="ct">Cancelación de la consulta.</param>
    /// <returns>Preparación con bloqueos funcionales o rechazo/error seguro correlacionado.</returns>
    Task<AppResponses<PreparacionRespuestaDto?>> Preparar(long respuestaId, long tareaId,
        ActorPreparacion actor, string requestId, CancellationToken ct = default);
}

/// <summary>Compone una consulta sin efectos después de acreditar responsabilidad y asignación Workflow.</summary>
/// <param name="lectura">Lecturas puras de identidad Gestión y contexto de respuesta.</param>
/// <param name="correo">Consulta del correo principal sin modificarlo.</param>
/// <param name="firmas">Consulta de firmantes autorizados.</param>
/// <param name="tipos">Catálogo de tipos de respuesta.</param>
/// <param name="politica">Reglas de canal, firma y bloqueos funcionales.</param>
/// <param name="logger">Registro correlacionado sin datos documentales ni causas crudas.</param>
/// <param name="identidadWorkflow">Relación persistida entre Gestión y usuario Workflow.</param>
/// <param name="tareasWorkflow">Estados activos de tarea para verificar la asignación efectiva.</param>
public sealed class PreparacionRespuestaService(IPreparacionRespuestaRepository lectura,
    ISolicitaCorreoElectronicoRemitenteRepository correo,
    ISolicitaListaFirmasAutorizadasDocumentoRepository firmas,
    ISolicitaListaTiposRespuestaRepository tipos,
    IPoliticaPreparacionRespuesta politica,
    ILogger<PreparacionRespuestaService> logger,
    IWorkflowPreviewIdentityRepository identidadWorkflow,
    IWorkflowTaskPreviewRepository tareasWorkflow) : IPreparacionRespuestaService
{
    /// <summary>Autoriza al responsable operativo vigente, preservando al propietario del alta y sin escribir datos.</summary>
    /// <param name="respuestaId">Respuesta solicitada; debe ser positiva.</param>
    /// <param name="tareaId">Tarea solicitada; debe coincidir con respuesta y asignación.</param>
    /// <param name="actor">Claims del actor autenticado y permiso efectivo.</param>
    /// <param name="requestId">Correlación del host; se genera una si falta.</param>
    /// <param name="ct">Cancelación, propagada sin convertirla en rechazo.</param>
    /// <returns>Envelope compatible con preparación, rechazo 400/403/409 o fallo de lectura 500.</returns>
    public async Task<AppResponses<PreparacionRespuestaDto?>> Preparar(long respuestaId, long tareaId,
        ActorPreparacion actor, string requestId, CancellationToken ct = default)
    {
        // Correlación interna del host; no aceptar texto de un request como mensaje de log.
        if (string.IsNullOrWhiteSpace(requestId)) requestId = Guid.NewGuid().ToString("N");
        var clock = Stopwatch.StartNew();
        var operation = LecturaPreparacion.Identidad;
        var motivo = "CONSULTA_AUTORIZADA";
        AppResponses<PreparacionRespuestaDto?> result;
        try
        {
            if (respuestaId <= 0 || tareaId <= 0 || actor.UsuarioId <= 0 || actor.EmpresaId <= 0 || string.IsNullOrWhiteSpace(actor.Alias))
            {
                motivo = "SOLICITUD_INVALIDA";
                result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_REQUEST_INVALID", requestId);
            }
            else if (!actor.GestionRespuesta)
            {
                motivo = "PERMISO_AUSENTE";
                result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId);
            }
            else
            {
                var identidad = await lectura.Identidad(actor.UsuarioId, actor.Alias, ct);
                if (identidad is null || identidad.Id != actor.UsuarioId || identidad.IdEmpresa != actor.EmpresaId)
                {
                    motivo = identidad is null ? "IDENTIDAD_NO_HABILITADA"
                        : identidad.Id != actor.UsuarioId ? "IDENTIDAD_NO_COINCIDENTE" : "EMPRESA_NO_COINCIDENTE";
                    result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId, operation);
                }
                else
                {
                    operation = LecturaPreparacion.Contexto;
                    var contexto = await lectura.Contexto(respuestaId, actor.Alias, ct);
                    if (contexto is null || contexto.IdArea <= 0 || identidad.IdArea <= 0 ||
                        contexto.IdArea != identidad.IdArea || contexto.IdResponsable != actor.UsuarioId)
                    {
                        motivo = contexto is null ? "CONTEXTO_NO_AUTORIZADO"
                            : contexto.IdArea <= 0 || identidad.IdArea <= 0 || contexto.IdArea != identidad.IdArea
                                ? "AREA_NO_COINCIDENTE" : "RESPONSABLE_NO_COINCIDENTE";
                        result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId, operation);
                    }
                    else if (contexto.IdTarea != tareaId || contexto.IdRuta is not > 0 || string.IsNullOrWhiteSpace(contexto.Radicado))
                    {
                        motivo = "CONTEXTO_INCONSISTENTE";
                        result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_CONTEXT_CONFLICT", requestId, operation);
                    }
                    else
                    {
                        var asignacion = await ValidarAsignacionWorkflowAsync(contexto, actor, ct);
                        if (asignacion.Codigo is not null)
                        {
                            motivo = asignacion.Motivo;
                            result = PreparacionRespuestaErrorResponseFactory.Failure(asignacion.Codigo, requestId, operation);
                        }
                        else result = await ComponerPreparacionAsync(contexto, identidad, actor, requestId, ct);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (UnauthorizedAccessException)
        {
            motivo = "DEPENDENCIA_NO_AUTORIZADA";
            result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId);
        }
        catch (Exception ex)
        {
            motivo = "LECTURA_FALLIDA";
            result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_READ_FAILED", requestId, operation, ex);
        }
        var metadata = result.meta?.Metadata;
        logger.LogInformation("stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId} requestId={RequestId} reason={Reason}",
            "preparacion", metadata?.GetValueOrDefault("Operation") ?? "Preparar", result.success ? "NONE" : result.message,
            result.meta?.Status, clock.ElapsedMilliseconds, actor.UsuarioId, requestId, motivo);
        return result;
    }

    /// <summary>Comprueba una identidad Workflow y un estado activo únicos del responsable en la ruta de respuesta.</summary>
    /// <param name="contexto">Contexto de respuesta previamente autorizado por responsable y área.</param>
    /// <param name="actor">Actor Gestión y alias Workflow de claims del servidor.</param>
    /// <param name="ct">Cancelación de las lecturas.</param>
    /// <returns>Código nulo si se acredita asignación; en otro caso, código público y motivo interno controlado.</returns>
    private async Task<(string? Codigo, string Motivo)> ValidarAsignacionWorkflowAsync(ContextoPreparacionRow contexto,
        ActorPreparacion actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(actor.AliasWorkflow)) return ("PREPARACION_FORBIDDEN", "ALIAS_WORKFLOW_AUSENTE");
        var identidades = await LeerOperacionConocidaAsync(LecturaPreparacion.Identidad, () =>
            identidadWorkflow.FindByManagementUserAsync(actor.UsuarioId, actor.AliasWorkflow, ct));
        if (identidades.Count > 1) return ("PREPARACION_CONTEXT_CONFLICT", "RELACION_WORKFLOW_AMBIGUA");
        if (identidades.Count == 0 || identidades[0].WorkflowUserId <= 0)
            return ("PREPARACION_FORBIDDEN", "RELACION_WORKFLOW_AUSENTE");
        var estados = await LeerOperacionConocidaAsync(LecturaPreparacion.Contexto, () =>
            tareasWorkflow.FindActiveAsync(contexto.IdTarea!.Value, actor.AliasWorkflow, ct));
        if (estados.Count > 1) return ("PREPARACION_CONTEXT_CONFLICT", "ESTADO_WORKFLOW_AMBIGUO");
        if (estados.Count == 0) return ("PREPARACION_FORBIDDEN", "ESTADO_WORKFLOW_AUSENTE");
        var estado = estados[0];
        if (estado.TaskId != contexto.IdTarea || estado.RouteId != contexto.IdRuta)
            return ("PREPARACION_CONTEXT_CONFLICT", "CONTEXTO_WORKFLOW_INCONSISTENTE");
        return estado.WorkflowUserId == identidades[0].WorkflowUserId
            ? (null, "ASIGNACION_ACREDITADA") : ("PREPARACION_FORBIDDEN", "ASIGNACION_AJENA");
    }

    /// <summary>Reúne la preparación y calcula su huella conservando el propietario con el valor del responsable, sin formalizar ni enviar.</summary>
    /// <param name="contexto">Respuesta y tarea cuya responsabilidad y asignación ya fueron autorizadas.</param>
    /// <param name="identidad">Identidad Gestión habilitada del responsable.</param>
    /// <param name="actor">Empresa y alias del actor autenticado para las lecturas.</param>
    /// <param name="requestId">Correlación de la respuesta HTTP.</param>
    /// <param name="ct">Cancelación de las lecturas.</param>
    /// <returns>Preparación con referencia v1 cuyo propietario procede del responsable y bloqueos funcionales; los fallos de lectura se propagan al llamador.</returns>
    private async Task<AppResponses<PreparacionRespuestaDto?>> ComponerPreparacionAsync(ContextoPreparacionRow contexto,
        IdentidadPreparacionRow identidad, ActorPreparacion actor, string requestId, CancellationToken ct)
    {
        var fuente = await lectura.Politica(contexto, actor.EmpresaId, actor.Alias, ct);
        var (policy, initialBlocks) = politica.Resolver(fuente);
        var blocks = initialBlocks.ToList();
        var solicitudes = await lectura.Solicitudes(contexto.IdRespuesta, actor.Alias, ct);
        var publicRequests = solicitudes.Select(x => new SolicitudPreparacionDto(x.Id, EstadoSolicitud(x), false)).ToArray();
        var pendiente = publicRequests.Any(x => x.Estado == "PENDIENTE");
        // El esquema legacy inspeccionado no enlaza decisión con versión documental y no define
        // política obligatoria de aprobación. No inferir "no requerida" de no tener solicitudes.
        var approval = new AprobacionPreparacionDto(pendiente ? "PENDIENTE" : "EVIDENCIA_NO_VERIFICADA", null, publicRequests);
        blocks.Add(pendiente ? new("PREPARACION_APROBACION_PENDIENTE", "Existe una solicitud de aprobación pendiente.")
            : new("PREPARACION_APROBACION_NO_VERIFICADA", "No se pudo acreditar el requisito y la vigencia documental de aprobación."));

        var email = new CorreoPrincipalPreparacionDto(null, "CONFIGURACION_INSUFICIENTE");
        if (contexto.IdPlantilla is > 0 && contexto.IdDestinatario is > 0)
        {
            email = await LeerOperacionConocidaAsync(LecturaPreparacion.Correo, async () =>
            {
                var diagnostic = new DatabaseOperationDiagnostics();
                var response = await correo.SolicitaCorreoElectronicoRemitenteAsync(contexto.IdPlantilla.Value,
                    contexto.IdDestinatario.Value, actor.Alias, diagnostic);
                diagnostic.ThrowIfFailed();
                if (!response.success) throw new LecturaPreparacionException(LecturaPreparacion.Correo);
                var value = string.IsNullOrWhiteSpace(response.data) ? null : response.data.Trim();
                var state = response.meta?.Status == "configuration_missing" ? "CONFIGURACION_INSUFICIENTE"
                    : value is null ? "AUSENTE" : EsCorreo(value) ? "VALIDO" : "INVALIDO";
                return new CorreoPrincipalPreparacionDto(value, state);
            });
        }
        if (email.Estado != "VALIDO") blocks.Add(new("PREPARACION_CORREO_PRINCIPAL_NO_DISPONIBLE",
            "El correo principal debe revisarse en la gestión autorizada del solicitante o radicación."));

        var signers = await LeerOperacionConocidaAsync(LecturaPreparacion.Firmas, async () =>
        {
            var diagnostic = new DatabaseOperationDiagnostics();
            var rows = await firmas.SolicitaListaFirmasAutorizadasDocumentoAsync(actor.UsuarioId, actor.Alias, diagnostic);
            diagnostic.ThrowIfFailed();
            // Solo autorización actual. No sumar firmantes por una aprobación sin versión verificada.
            return rows.Select(x => new FirmantePreparacionDto(x.Id, x.NombreRemitente ?? "", x.CargoRemite ?? ""))
                .Append(new(identidad.Id, identidad.Nombre, identidad.Cargo)).Where(x => x.Id > 0 && !string.IsNullOrWhiteSpace(x.Nombre))
                .GroupBy(x => x.Id).Select(x => x.First()).OrderBy(x => x.Id).ToArray();
        });
        var previous = await lectura.UltimoFirmante(contexto.IdRespuesta, actor.Alias, ct);
        long? selected = previous is > 0 && signers.Any(x => x.Id == previous) ? previous : null;
        if (signers.Length == 0) blocks.Add(new("PREPARACION_SIN_FIRMANTES", "No hay firmantes autorizados disponibles."));
        var catalog = await LeerOperacionConocidaAsync(LecturaPreparacion.Tipos, async () =>
        {
            var diagnostic = new DatabaseOperationDiagnostics();
            var rows = await tipos.SolicitaListaTiposRespuestaAsync(actor.Alias, diagnostic);
            diagnostic.ThrowIfFailed();
            return rows.Select(x => new TipoRespuestaPreparacionDto(x.Id, x.Descripcion)).ToArray();
        });
        if (catalog.Length == 0) blocks.Add(new("PREPARACION_TIPOS_VACIOS", "No hay tipos de respuesta activos."));
        var documents = await lectura.Documentos(contexto.IdRespuesta, actor.Alias, ct);
        if (documents.Count != 1) blocks.Add(new("PREPARACION_DOCUMENTO_NO_UNIVOCO", "No hay una versión única del borrador para la futura confirmación."));
        // Huella del contenido persistido; no devuelve HTML ni pretende que UPDATED_AT sea rowversion.
        var documentReferences = documents.OrderBy(x => x.DocumentId).Select(x => new
        {
            x.DocumentId, x.UpdatedAt, x.TemplateId, x.TemplateVersion, x.StatusCode,
            ContentHash = Hash(x.DocumentHtml)
        }).ToArray();
        // Conserva la estructura v1 y toma el propietario del responsable operativo, sin mutar el contexto leído.
        var contextoReferencia = new
        {
            contexto.IdRespuesta, contexto.IdTarea, contexto.IdRuta, contexto.IdResponsable,
            IdPropietario = (int?)contexto.IdResponsable,
            contexto.IdArea, contexto.IdPlantilla, contexto.IdDestinatario, contexto.Radicado,
            contexto.Destinatario, contexto.FechaVence, contexto.IdDocumento, contexto.Actualizado
        };
        var reference = "v1:" + Hash(JsonSerializer.Serialize(new { actor.EmpresaId, actor.UsuarioId,
            contexto = contextoReferencia, fuente, solicitudes, email, signers, selected, catalog, documents = documentReferences }));
        return new()
        {
            success = true, message = "OK", errors = [],
            meta = new() { RequestId = requestId, Status = blocks.Count > 0 ? "blocked" : "success", ResponseVersion = "preparacion-v1" },
            data = new()
            {
                Contexto = new(contexto.IdRespuesta, contexto.IdTarea!.Value, contexto.Radicado!, contexto.Destinatario, contexto.FechaVence),
                CorreoPrincipal = email, Aprobacion = approval, Firmantes = signers, FirmanteSeleccionadoId = selected,
                RazonSeleccionFirmante = selected.HasValue ? "Último firmante del formato con autorización vigente." : "Seleccione un firmante autorizado.",
                TiposRespuesta = catalog, Politica = policy, ReferenciaPreparacion = reference, Bloqueos = blocks
            }
        };
    }

    private static string EstadoSolicitud(SolicitudPreparacionRow row) => row.Estado switch
    {
        4 => "ANULADA", 0 when row.FechaDecision is null => "PENDIENTE",
        1 when row.FechaDecision.HasValue => "APROBACION_NO_VERIFICADA",
        2 => "DESFAVORABLE", 3 => "ARCHIVADA", _ => "DESCONOCIDA"
    };
    private static bool EsCorreo(string value) => MailAddress.TryCreate(value, out var address)
        && string.Equals(address.Address, value, StringComparison.OrdinalIgnoreCase);
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    /// <summary>Ejecuta una lectura conservando la causa y la operación, sin reinterpretar cancelaciones.</summary>
    /// <typeparam name="T">Tipo del resultado que entrega la dependencia.</typeparam>
    /// <param name="operation">Operación interna controlada que contextualiza un fallo.</param>
    /// <param name="action">Lectura asíncrona que no debe modificar datos.</param>
    /// <returns>El resultado original; propaga cancelación y envuelve otros fallos con su causa interna.</returns>
    private static async Task<T> LeerOperacionConocidaAsync<T>(LecturaPreparacion operation, Func<Task<T>> action)
    {
        try { return await action(); }
        catch (OperationCanceledException) { throw; }
        catch (LecturaPreparacionException) { throw; }
        catch (Exception ex) { throw new LecturaPreparacionException(operation, ex); }
    }
}
