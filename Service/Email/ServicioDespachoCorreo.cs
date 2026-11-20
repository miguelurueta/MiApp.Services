using System.Diagnostics;
using System.Net.Mail;
using System.Text.Json;
using MiApp.DTOs.DTOs.Email.Core;
using MiApp.DTOs.DTOs.Email.Queue;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Email;
using MiApp.Repository.Repositorio.Email;
using MiApp.Services.Service.Email.Queue;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MiApp.Services.Service.Email.Attachments;

namespace MiApp.Services.Service.Email;

/// <summary>Valida y persiste el despacho antes de publicar. Nunca envia correos ni accede a SQL.</summary>
public sealed class ServicioDespachoCorreo(
    IRepositorioCorreo repositorio, IServicioColaCorreo cola, IIdempotencyKeyFactory idempotencyFactory,
    IOptions<EmailDispatchOptions> options, ILogger<ServicioDespachoCorreo> logger, IEmailRecipientExistenceValidator? recipientExistenceValidator,
    IEmailAttachmentStore? attachmentStore, IEmailAttachmentContextAccessor? attachmentContext,
    IOptions<EmailAttachmentOptions>? attachmentOptions) : IServiceDespachoCorreo
{
    public ServicioDespachoCorreo(IRepositorioCorreo repositorio, IServicioColaCorreo cola,
        IIdempotencyKeyFactory idempotencyFactory, IOptions<EmailDispatchOptions> options,
        ILogger<ServicioDespachoCorreo> logger, IEmailRecipientExistenceValidator? recipientExistenceValidator = null)
        : this(repositorio, cola, idempotencyFactory, options, logger, recipientExistenceValidator, null, null, null) { }
    private static readonly ActivitySource ActivitySource = new("MiApp.Email.Service");
    private readonly EmailDispatchOptions _options = options.Value;
    private static readonly HashSet<string> Documentary = ["RESPUESTA_CORRESPONDENCIA", "RADICACION_ENTRADA", "RADICACION_SALIDA", "ENVIO_DOCUMENTO_OFICIAL"];

    [Obsolete("Use the overload that receives idEmpresa from the authenticated company claim.")]
    public Task<AppResponses<RespuestaEnvioCorreoDto>> SolicitarEnvioAsync(
        SolicitudEnvioCorreoDto solicitud, string defaultDbAlias,
        CancellationToken cancellationToken) =>
        SolicitarEnvioAsync(solicitud, defaultDbAlias, idEmpresa: 0, cancellationToken);

    public async Task<AppResponses<RespuestaEnvioCorreoDto>> SolicitarEnvioAsync(
        SolicitudEnvioCorreoDto solicitud, string defaultDbAlias, int idEmpresa, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var fallbackActivity = Activity.Current is null
            ? new Activity("EmailService.RequestDispatch").SetIdFormat(ActivityIdFormat.W3C).Start() : null;
        var requestId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        var started = Stopwatch.GetTimestamp();
        var stage = "validation";
        var operation = "Validate";
        var code = "";
        var partialSuccess = false;
        using var activity = ActivitySource.StartActivity("EmailService.RequestDispatch");
        activity?.SetTag("requestId", requestId);
        AppResponses<RespuestaEnvioCorreoDto> Fail(string error, object[]? upstreamErrors = null, Exception? cause = null)
        { code = error; return Failure<RespuestaEnvioCorreoDto>(error, requestId, stage, operation, cause, upstreamErrors); }
        try
        {
            if (idEmpresa <= 0) return Fail("EMAIL_COMPANY_REQUIRED");
            if (!_options.IsValid()) return Fail("EMAIL_OPTIONS_INVALID");
            if (solicitud is null || !Required(defaultDbAlias, 120)) return Fail("EMAIL_REQUEST_INVALID");
            var sourceDbAlias = defaultDbAlias.Trim();

            var routedSource = !string.Equals(sourceDbAlias, _options.DefaultDbAlias.Trim(), StringComparison.OrdinalIgnoreCase);

            if (routedSource && !_options.AcceptedSourceDbAliases.Contains(sourceDbAlias, StringComparer.OrdinalIgnoreCase))

                return Fail("EMAIL_DATABASE_ALIAS_INVALID");

            if (routedSource) defaultDbAlias = _options.DefaultDbAlias.Trim();
            var validation = Validate(solicitud, out var to, out var cc, out var bcc, out var partial);
            if (validation is not null) return Fail(validation);
            partialSuccess = partial;
            if (_options.EnableRecipientExistenceValidation)
            {
                if (recipientExistenceValidator is null) return Fail("EMAIL_RECIPIENT_VALIDATION_UNAVAILABLE");
                var addresses = to.Concat(cc).Concat(bcc).Select(x => x.Email).ToArray();
                operation = "ValidateAsync";
            var existence = await recipientExistenceValidator.ValidateAsync(addresses, ct).ConfigureAwait(false);
                if (!existence.IsSupported) return Fail("EMAIL_RECIPIENT_VALIDATION_UNAVAILABLE");
                if (existence.InvalidAddresses.Count > 0) return Fail("EMAIL_RECIPIENT_NOT_FOUND");
            }

            stage = "catalogs";
            var processCode = solicitud.CodigoProceso.Trim();
            operation = "ObtenerProcesoAsync";
            var process = await repositorio.ObtenerProcesoAsync(processCode, defaultDbAlias, ct);
            if (!process.success) return Fail("EMAIL_REPOSITORY_ERROR", process.errors);
            if (process.data is null || process.data.Estado != 1) return Fail("EMAIL_PROCESS_NOT_FOUND");
            if ((process.data.RequiereRadicado != 0 || Documentary.Contains(processCode)) && string.IsNullOrWhiteSpace(solicitud.NumeroRadicado))
                return Fail("EMAIL_RADICADO_REQUIRED");
            if (processCode is "NOTIFICACION_TAREA_WORKFLOW" or "ALERTA_VENCIMIENTO" && solicitud.EntidadNegocio.Trim() != "workflow_tarea")
                return Fail("EMAIL_WORKFLOW_REQUIRED");
            if (processCode is "LOGIN_OTP" or "RECUPERACION_CLAVE" && solicitud.EntidadNegocio.Trim() != "usuarios")
                return Fail("EMAIL_USER_REQUIRED");
            var providerCode = Clean(solicitud.ProveedorEnvio) ?? process.data.ProveedorEnvioDefecto;
            var typeCode = Clean(solicitud.TipoEnvio) ?? process.data.TipoEnvioDefecto;
            if (providerCode is not ("AZURE_ACS" or "CERTIMAIL")) return Fail("EMAIL_PROVIDER_INVALID");
            if (typeCode is not ("NORMAL" or "CERTIFICADO")) return Fail("EMAIL_TYPE_INVALID");
            operation = "ObtenerProveedorAsync";
            var provider = await repositorio.ObtenerProveedorAsync(providerCode, defaultDbAlias, ct);
            if (!provider.success) return Fail("EMAIL_REPOSITORY_ERROR", provider.errors);
            if (provider.data is null || provider.data.Estado != 1) return Fail("EMAIL_PROVIDER_INVALID");
            operation = "ObtenerTipoEnvioAsync";
            var type = await repositorio.ObtenerTipoEnvioAsync(typeCode, defaultDbAlias, ct);
            if (!type.success) return Fail("EMAIL_REPOSITORY_ERROR", type.errors);
            if (type.data is null || type.data.Estado != 1) return Fail("EMAIL_TYPE_INVALID");

            stage = "sender";
            operation = "ObtenerRemitentesEmpresaAsync";
            var senders = await repositorio.ObtenerRemitentesEmpresaAsync(idEmpresa, Clean(solicitud.FromEmail), defaultDbAlias, ct);
            ct.ThrowIfCancellationRequested();
            if (!senders.success) return Fail("EMAIL_REPOSITORY_ERROR", senders.errors);
            if (senders.data is null || senders.data.Count == 0) return Fail("EMAIL_SENDER_NOT_CONFIGURED");
            if (senders.data.Count != 1) return Fail("EMAIL_SENDER_SELECTION_REQUIRED");
            var sender = senders.data[0];
            if (sender.IdEmpresa != idEmpresa || sender.Estado != 1 || !Address(sender.FromEmail)
                || !Optional(sender.NombreRemitente, 150)
                || (Clean(solicitud.FromEmail) is string selected && !sender.FromEmail.Trim().Equals(selected, StringComparison.OrdinalIgnoreCase)))
                return Fail("EMAIL_SENDER_CONFIGURATION_INVALID");

            var now = DateTime.UtcNow;
            var entity = new RaEmailOutbox
            {
                IdEmailProceso = process.data.IdEmailProceso, CodigoProceso = processCode,
                EntidadNegocio = solicitud.EntidadNegocio.Trim(), IdEntidadNegocio = solicitud.IdEntidadNegocio.Trim(),
                NumeroRadicado = Clean(solicitud.NumeroRadicado), ReferenciaFuncional = Reference(solicitud),
                CorrelationId = Clean(solicitud.CorrelationId) ?? Guid.NewGuid().ToString("N"),
                FromEmail = sender.FromEmail.Trim().ToLowerInvariant(), FromName = Clean(sender.NombreRemitente),
                ToEmails = JsonSerializer.Serialize(to), CcEmails = JsonSerializer.Serialize(cc), BccEmails = JsonSerializer.Serialize(bcc),
                Subject = solicitud.Subject.Trim(), HtmlBody = solicitud.HtmlBody, TextBody = solicitud.TextBody,
                ProveedorEnvio = providerCode, TipoEnvio = typeCode,
                RequiereCertificado = solicitud.RequiereCertificado || process.data.RequiereCertificado != 0 || typeCode == "CERTIFICADO" ? 1 : 0,
                EstadoEnvio = "EN_COLA", Estado = 1, TipoOperacion = "ENVIO", CreatedAt = now, QueuedAt = now
            };
            if (entity.RequiereCertificado != 0 && provider.data.PermiteCertificado != 1) return Fail("EMAIL_PROVIDER_INVALID");
            if (entity.ReferenciaFuncional?.Length > 150) return Fail("EMAIL_REQUEST_INVALID");
            IReadOnlyList<RaEmailOutboxAdjunto> preparedAttachments = [];
            if (solicitud.Adjuntos is null) return Fail("EMAIL_ATTACHMENT_INVALID");
            if (solicitud.Adjuntos.Count > 0)
            {
                stage = "attachments";
                operation = "ValidateAttachmentPolicy";
                var policy = attachmentOptions?.Value;
                if (policy?.Enabled != true || attachmentStore is null || attachmentContext is null)
                    return Fail("EMAIL_ATTACHMENTS_DISABLED");
                if (solicitud.Adjuntos.Count > policy.MaxAttachments
                    || solicitud.Adjuntos.Any(string.IsNullOrWhiteSpace)
                    || solicitud.Adjuntos.Distinct(StringComparer.Ordinal).Count() != solicitud.Adjuntos.Count)
                    return Fail("EMAIL_ATTACHMENT_INVALID");
                if (providerCode != "AZURE_ACS") return Fail("EMAIL_ATTACHMENT_PROVIDER_UNAVAILABLE");
                var context = attachmentContext.Get(solicitud, sourceDbAlias, idEmpresa);
                var files = new List<RaEmailOutboxAdjunto>();
                foreach (var reference in solicitud.Adjuntos)
                {
                    operation = "DescribeAsync";
                    var prepared = await attachmentStore.DescribeAsync(reference, context, ct);
                    var metadata = JsonSerializer.Deserialize<RaEmailOutboxAdjunto>(JsonSerializer.Serialize(prepared.Metadata))!;
                    metadata.Orden = files.Count + 1;
                    files.Add(metadata);
                }
                operation = "ValidateAttachmentManifest";
                EmailAttachmentManifest.Validate(files, policy, entity);
                preparedAttachments = files;
                entity.CantidadAdjuntos = files.Count;
                entity.HashManifiestoAdjuntos = EmailAttachmentManifest.Hash(files);
                entity.CreatedBy = context.UserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            // A shared database and sender must not allow replay across companies.
            var sourceKey = Clean(solicitud.IdempotencyKey) ?? idempotencyFactory.Crear(entity, defaultDbAlias);
            // Keep existing direct-DA keys unchanged; distinguish routed source modules within the same company.
            if (routedSource) sourceKey = "source:" + sourceDbAlias.ToUpperInvariant() + "\0" + sourceKey;
            entity.IdempotencyKey = "email:empresa:" + idEmpresa.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" +
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(sourceKey)));
            stage = "idempotency";
            operation = "ObtenerEnvioPorIdempotenciaAsync";
            var existing = await repositorio.ObtenerEnvioPorIdempotenciaAsync(entity.IdempotencyKey, defaultDbAlias, ct);
            if (!existing.success) return Fail("EMAIL_REPOSITORY_ERROR", existing.errors);
            if (existing.data is not null)
            {
                operation = "EsEquivalente";
                var replay = Replay(existing.data, entity, partial, requestId);
                if (!replay.success) code = "EMAIL_IDEMPOTENCY_CONFLICT";
                return replay;
            }

            ct.ThrowIfCancellationRequested();
            entity.MessageId = Guid.NewGuid().ToString("N");
            var reservation = new RaEmailIdempotencia
            {
                IdempotencyKey = entity.IdempotencyKey, MessageId = entity.MessageId, CorrelationId = entity.CorrelationId,
                CodigoProceso = entity.CodigoProceso, EntidadNegocio = entity.EntidadNegocio, IdEntidadNegocio = entity.IdEntidadNegocio,
                NumeroRadicado = entity.NumeroRadicado, ReferenciaFuncional = entity.ReferenciaFuncional, Estado = 1, CreatedAt = now
            };
            var initialState = new RaEmailEstado
            {
                MessageId = entity.MessageId, CorrelationId = entity.CorrelationId, CodigoProceso = entity.CodigoProceso,
                EntidadNegocio = entity.EntidadNegocio, IdEntidadNegocio = entity.IdEntidadNegocio,
                NumeroRadicado = entity.NumeroRadicado, ReferenciaFuncional = entity.ReferenciaFuncional,
                ProveedorEnvio = providerCode, TipoEnvio = typeCode, EstadoEnvio = "EN_COLA", Estado = 1, CreatedAt = now
            };
            stage = "persistence";
            operation = "RegistrarDespachoAtomicoAsync";
            var result = preparedAttachments.Count == 0
                ? await repositorio.RegistrarDespachoAtomicoAsync(entity, reservation, initialState, defaultDbAlias, ct)
                : await repositorio.RegistrarDespachoConAdjuntosAtomicoAsync(entity, reservation, initialState, preparedAttachments, defaultDbAlias, ct);
            if (!result.success)
            {
                if (result.errors?.OfType<AppError>().Any(e => e.Code == "EMAIL_IDEMPOTENCY_DUPLICATE") == true)
                {
                    operation = "ObtenerEnvioPorIdempotenciaAsync";
                    var winner = await repositorio.ObtenerEnvioPorIdempotenciaAsync(entity.IdempotencyKey, defaultDbAlias, ct);
                    if (winner.success && winner.data is not null)
                    {
                        operation = "EsEquivalente";
                        var replay = Replay(winner.data, entity, partial, requestId);
                        if (!replay.success) code = "EMAIL_IDEMPOTENCY_CONFLICT";
                        return replay;
                    }
                    return Fail("EMAIL_REPOSITORY_ERROR", winner.errors);
                }
                return Fail("EMAIL_REPOSITORY_ERROR", result.errors);
            }
            if (result.data <= 0) return Fail("EMAIL_REPOSITORY_ERROR");
            entity.IdEmailOutbox = result.data;
            activity?.SetTag("email.message_id", entity.MessageId);
            stage = "publish";
            try
            {
                ct.ThrowIfCancellationRequested();
                operation = "PublicarAsync";
                await cola.PublicarAsync(new EmailQueueMessageV1
                {
                    IdEmailOutbox = entity.IdEmailOutbox, MessageId = entity.MessageId, CorrelationId = entity.CorrelationId,
                    CodigoProceso = entity.CodigoProceso!, EntidadNegocio = entity.EntidadNegocio!, IdEntidadNegocio = entity.IdEntidadNegocio!,
                    NumeroRadicado = entity.NumeroRadicado ?? "", ReferenciaFuncional = entity.ReferenciaFuncional ?? "",
                    ProveedorEnvio = providerCode, TipoEnvio = typeCode, RequiereCertificado = entity.RequiereCertificado, CreatedAtUtc = now
                }, ct);
                var expectedAttempt = entity.Intento;
                var publishedSnapshot = System.Text.Json.JsonSerializer.Deserialize<RaEmailOutbox>(System.Text.Json.JsonSerializer.Serialize(entity))!;
                publishedSnapshot.EstadoEnvio = "PUBLICADO";
                publishedSnapshot.Intento = Math.Max(entity.Intento, 1);
                publishedSnapshot.LastAttemptAt = DateTime.UtcNow;
                operation = "ActualizarEstadoOutboxCondicionalAsync";
                var publicationState = await repositorio.ActualizarEstadoOutboxCondicionalAsync(publishedSnapshot, "EN_COLA", expectedAttempt, defaultDbAlias, ct);
                if (!publicationState.success || !publicationState.data)
                    logger.LogWarning("Email publication state not confirmed. MessageId={MessageId}", entity.MessageId);
                // Preserve the existing HTTP response state; persistence distinguishes broker publication.
                entity.EstadoEnvio = "ENVIANDO";
                entity.Intento = publishedSnapshot.Intento;
                entity.LastAttemptAt = publishedSnapshot.LastAttemptAt;
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception exception)
            {
                var failure = Fail("EMAIL_QUEUE_PUBLISH_ERROR", cause: exception);
                failure.data = Response(entity, false);
                failure.meta!.Metadata!["persisted"] = true;
                failure.meta.Metadata["recoveryRequired"] = true;
                failure.meta.Metadata["publicationOutcome"] = "unknown";
                return failure;
            }
            return Success(entity, false, partial, requestId);
        }
        catch (EmailAttachmentException exception) { return Fail(exception.Code, cause: exception); }
        catch (OperationCanceledException) { code = "EMAIL_CANCELLED"; throw; }
        catch (Exception exception) { return Fail("EMAIL_SERVICE_ERROR", cause: exception); }
        finally
        {
            activity?.SetTag("stage", stage);
            activity?.SetTag("errorCode", code);
            var metaStatus = code.Length > 0 ? "ERROR" : partialSuccess ? "partial_success" : "OK";
            activity?.SetTag("metaStatus", metaStatus);
            if (code.Length > 0) activity?.SetStatus(ActivityStatusCode.Error, code);
            logger.LogInformation("Email dispatch requestId={requestId} stage={stage} operation={operation} durationMs={durationMs} errorCode={errorCode} metaStatus={metaStatus}",
                requestId, stage, operation, Stopwatch.GetElapsedTime(started).TotalMilliseconds, code, metaStatus);
        }
    }

    public async Task<AppResponses<IReadOnlyList<RaEmailEstado>>> ConsultarEstadosAsync(string messageId, string defaultDbAlias, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var requestId = Activity.Current?.TraceId.ToString() ?? Guid.NewGuid().ToString("N");
        if (!Required(messageId, 80) || !Required(defaultDbAlias, 120)) return Failure<IReadOnlyList<RaEmailEstado>>("EMAIL_REQUEST_INVALID", requestId, "validation", "ConsultarEstadosAsync");
        try
        {
            var states = await repositorio.ObtenerEstadosPorMessageIdAsync(messageId.Trim(), defaultDbAlias, ct);
            if (!states.success) return Failure<IReadOnlyList<RaEmailEstado>>("EMAIL_REPOSITORY_ERROR", requestId, "states", "ObtenerEstadosPorMessageIdAsync", upstreamErrors: states.errors);
            return new() { success = true, message = "OK", data = states.data ?? [], meta = new() { RequestId = requestId, Status = "OK" }, errors = [] };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception exception) { return Failure<IReadOnlyList<RaEmailEstado>>("EMAIL_REPOSITORY_ERROR", requestId, "states", "ObtenerEstadosPorMessageIdAsync", exception); }
    }

    private string? Validate(SolicitudEnvioCorreoDto request, out List<CorreoDestinatarioDto> to,
        out List<CorreoDestinatarioDto> cc, out List<CorreoDestinatarioDto> bcc, out bool partial)
    {
        to = []; cc = []; bcc = []; partial = false;
        if (!Required(request.CodigoProceso, 80) || !Required(request.EntidadNegocio, 100) || !Required(request.IdEntidadNegocio, 100)
            || !Optional(request.NumeroRadicado, 80) || !Optional(request.ReferenciaFuncional, 150)
            || !Optional(request.IdempotencyKey, 180) || !Optional(request.FromName, 255)
            || !Optional(request.CorrelationId, 120) || !Optional(request.ProveedorEnvio, 50) || !Optional(request.TipoEnvio, 50)) return "EMAIL_REQUEST_INVALID";
        if (string.IsNullOrWhiteSpace(request.CorrelationId) && !_options.GenerateCorrelationIdIfMissing) return "EMAIL_CORRELATION_REQUIRED";
        if (!string.IsNullOrWhiteSpace(request.CorrelationId) && request.CorrelationId.Trim().Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('-' or '_' or '.' or ':')))
            return "EMAIL_CORRELATION_INVALID";
        if (!Required(request.Subject, _options.MaxSubjectLength) || (Clean(request.FromEmail) is not null && !Address(request.FromEmail))
            || (string.IsNullOrWhiteSpace(request.HtmlBody) && string.IsNullOrWhiteSpace(request.TextBody))
            || request.HtmlBody?.Length > _options.MaxHtmlBodyLength || request.TextBody?.Length > _options.MaxTextBodyLength) return "EMAIL_CONTENT_INVALID";
        if (request.To is null || request.To.Count == 0 || request.Cc is null || request.Bcc is null
            || (long)request.To.Count + request.Cc.Count + request.Bcc.Count > _options.MaxRecipients
            || request.Cc.Count > _options.MaxCcRecipients || request.Bcc.Count > _options.MaxBccRecipients) return "EMAIL_RECIPIENTS_INVALID";
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var discarded = false;
        bool CleanRecipients(IReadOnlyList<CorreoDestinatarioDto> source, List<CorreoDestinatarioDto> destination)
        {
            foreach (var recipient in source)
            {
                if (recipient is not null && (Control(recipient.Email) || Control(recipient.Name))) return false;
                if (recipient is null || !Address(recipient.Email) || !Optional(recipient.Name, 255)) { discarded = true; continue; }
                var email = recipient.Email.Trim().ToLowerInvariant();
                if (seen.Add(email)) destination.Add(new() { Email = email, Name = Clean(recipient.Name) });
            }
            return true;
        }
        if (!CleanRecipients(request.To, to) || !CleanRecipients(request.Cc, cc) || !CleanRecipients(request.Bcc, bcc)
            || to.Count == 0 || discarded) return "EMAIL_RECIPIENTS_INVALID";
        partial = discarded;
        return null;
    }

    private AppResponses<RespuestaEnvioCorreoDto> Replay(RaEmailOutbox original, RaEmailOutbox candidate, bool partial, string requestId)
        => idempotencyFactory.EsEquivalente(original, candidate, _options.EnableStrictIdempotency)
            ? Success(original, true, partial, requestId) : Failure<RespuestaEnvioCorreoDto>("EMAIL_IDEMPOTENCY_CONFLICT", requestId, "idempotency", "EsEquivalente");

    private static string? Reference(SolicitudEnvioCorreoDto request) => Clean(request.ReferenciaFuncional) ?? request.CodigoProceso.Trim() switch
    {
        "LOGIN_OTP" or "RECUPERACION_CLAVE" => "usuario:" + request.IdEntidadNegocio.Trim(),
        "NOTIFICACION_TAREA_WORKFLOW" => "workflow_tarea:" + request.IdEntidadNegocio.Trim(),
        "ALERTA_VENCIMIENTO" => "alerta_vencimiento:" + request.IdEntidadNegocio.Trim(),
        "RESPUESTA_CORRESPONDENCIA" or "RADICACION_ENTRADA" or "RADICACION_SALIDA" => "radicado:" + Clean(request.NumeroRadicado),
        "ENVIO_DOCUMENTO_OFICIAL" => "documento_oficial:" + request.IdEntidadNegocio.Trim(),
        _ => request.EntidadNegocio.Trim() + ":" + request.IdEntidadNegocio.Trim()
    };
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static bool Control(string? value) => value?.Any(char.IsControl) == true;
    private static bool Required(string? value, int limit) => !string.IsNullOrWhiteSpace(value) && value.Length <= limit && !Control(value);
    private static bool Optional(string? value, int limit) => value is null || (value.Length <= limit && !Control(value));
    private static bool Address(string? value) => Required(value, 255) && MailAddress.TryCreate(value!.Trim(), out var address)
        && address.Address.Equals(value.Trim(), StringComparison.OrdinalIgnoreCase) && address.Host.Contains('.');

    private static RespuestaEnvioCorreoDto Response(RaEmailOutbox entity, bool replay) => new()
    {
        IdEmailOutbox = entity.IdEmailOutbox, MessageId = entity.MessageId, CorrelationId = entity.CorrelationId,
        CodigoProceso = entity.CodigoProceso ?? "", EntidadNegocio = entity.EntidadNegocio ?? "", IdEntidadNegocio = entity.IdEntidadNegocio ?? "",
        NumeroRadicado = entity.NumeroRadicado, ReferenciaFuncional = entity.ReferenciaFuncional,
        ProveedorEnvio = entity.ProveedorEnvio, TipoEnvio = entity.TipoEnvio, EstadoEnvio = entity.EstadoEnvio, FueIdempotente = replay
    };
    private static AppResponses<RespuestaEnvioCorreoDto> Success(RaEmailOutbox entity, bool replay, bool partial, string requestId) => new()
    {
        success = true, message = replay ? "Solicitud idempotente recuperada." : "Solicitud publicada.", data = Response(entity, replay), errors = [],
        meta = new() { RequestId = requestId, Status = partial ? "partial_success" : "OK",
            Metadata = new() { ["PartialSuccess"] = partial, ["idempotent"] = replay, ["Code"] = replay ? "EMAIL_IDEMPOTENCY_EXISTS" : "EMAIL_QUEUED" } }
    };
    private static AppResponses<T> Failure<T>(string code, string requestId, string stage = "validation", string operation = "SolicitarEnvioAsync", Exception? cause = null, object[]? upstreamErrors = null) => new()
    {
        success = false, message = code switch
        {
            "EMAIL_QUEUE_PUBLISH_ERROR" => "El correo fue registrado; la publicacion requiere recuperacion.",
            "EMAIL_IDEMPOTENCY_CONFLICT" => "La clave ya pertenece a una solicitud diferente.",
            "EMAIL_REPOSITORY_ERROR" or "EMAIL_SERVICE_ERROR" => "No fue posible completar la solicitud.",
            _ => "La solicitud de correo no cumple las validaciones requeridas."
        },
        meta = new() { RequestId = requestId, Status = "ERROR", Metadata = EmailFailureDiagnostics.CreateMetadata(stage, operation, cause, upstreamErrors) },
        errors = [new AppError { Type = "EmailDispatch", Code = code, Message = "Solicitud de correo no completada.", UserMessage = "Revise la solicitud o contacte soporte con el identificador de seguimiento." }]
    };
}
