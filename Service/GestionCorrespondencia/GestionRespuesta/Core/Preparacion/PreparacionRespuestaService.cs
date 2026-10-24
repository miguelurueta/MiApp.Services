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

namespace MiApp.Services.Service.GestionCorrespondencia.GestionRespuesta.Core.Preparacion;

public sealed record ActorPreparacion(int UsuarioId, int EmpresaId, string Alias, bool GestionRespuesta);

public interface IPreparacionRespuestaService
{
    Task<AppResponses<PreparacionRespuestaDto?>> Preparar(long respuestaId, long tareaId,
        ActorPreparacion actor, string requestId, CancellationToken ct = default);
}

public sealed class PreparacionRespuestaService(IPreparacionRespuestaRepository lectura,
    ISolicitaCorreoElectronicoRemitenteRepository correo,
    ISolicitaListaFirmasAutorizadasDocumentoRepository firmas,
    ISolicitaListaTiposRespuestaRepository tipos,
    IPoliticaPreparacionRespuesta politica,
    ILogger<PreparacionRespuestaService> logger) : IPreparacionRespuestaService
{
    public async Task<AppResponses<PreparacionRespuestaDto?>> Preparar(long respuestaId, long tareaId,
        ActorPreparacion actor, string requestId, CancellationToken ct = default)
    {
        // Correlación interna del host; no aceptar texto de un request como mensaje de log.
        if (string.IsNullOrWhiteSpace(requestId)) requestId = Guid.NewGuid().ToString("N");
        var clock = Stopwatch.StartNew();
        var operation = LecturaPreparacion.Identidad;
        AppResponses<PreparacionRespuestaDto?> result;
        try
        {
            if (respuestaId <= 0 || tareaId <= 0 || actor.UsuarioId <= 0 || actor.EmpresaId <= 0 || string.IsNullOrWhiteSpace(actor.Alias))
                result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_REQUEST_INVALID", requestId);
            else if (!actor.GestionRespuesta)
                result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId);
            else
            {
                var identidad = await lectura.Identidad(actor.UsuarioId, actor.Alias, ct);
                if (identidad is null || identidad.IdEmpresa != actor.EmpresaId)
                    result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId, operation);
                else
                {
                    operation = LecturaPreparacion.Contexto;
                    var contexto = await lectura.Contexto(respuestaId, actor.Alias, ct);
                    if (contexto is null || contexto.IdArea != identidad.IdArea ||
                        (contexto.IdPropietario is > 0 ? contexto.IdPropietario : contexto.IdResponsable) != actor.UsuarioId)
                        result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId, operation);
                    else if (contexto.IdTarea != tareaId || contexto.IdRuta is not > 0 || string.IsNullOrWhiteSpace(contexto.Radicado))
                        result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_CONTEXT_CONFLICT", requestId, operation);
                    else result = await Assemble(contexto, identidad, actor, requestId, ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (UnauthorizedAccessException)
        {
            result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_FORBIDDEN", requestId);
        }
        catch (Exception ex)
        {
            result = PreparacionRespuestaErrorResponseFactory.Failure("PREPARACION_READ_FAILED", requestId, operation, ex);
        }
        var metadata = result.meta?.Metadata;
        logger.LogInformation("stage={Stage} operation={Operation} errorCode={ErrorCode} metaStatus={MetaStatus} durationMs={DurationMs} usuarioId={UsuarioId} requestId={RequestId}",
            "preparacion", metadata?.GetValueOrDefault("Operation") ?? "Preparar", result.success ? "NONE" : result.message,
            result.meta?.Status, clock.ElapsedMilliseconds, actor.UsuarioId, requestId);
        return result;
    }

    private async Task<AppResponses<PreparacionRespuestaDto?>> Assemble(ContextoPreparacionRow contexto,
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
            email = await ReadKnown(LecturaPreparacion.Correo, async () =>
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

        var signers = await ReadKnown(LecturaPreparacion.Firmas, async () =>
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
        var catalog = await ReadKnown(LecturaPreparacion.Tipos, async () =>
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
        var reference = "v1:" + Hash(JsonSerializer.Serialize(new { actor.EmpresaId, actor.UsuarioId,
            contexto, fuente, solicitudes, email, signers, selected, catalog, documents = documentReferences }));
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
    private static async Task<T> ReadKnown<T>(LecturaPreparacion operation, Func<Task<T>> action)
    {
        try { return await action(); }
        catch (LecturaPreparacionException) { throw; }
        catch (Exception ex) { throw new LecturaPreparacionException(operation, ex); }
    }
}
