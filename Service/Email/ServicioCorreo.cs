using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using MiApp.DTOs.DTOs.Email.Core;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Email;
using MiApp.Repository.Repositorio.Email;

namespace MiApp.Services.Service.Email;

public interface IServicioCorreo
{
    Task<AppResponses<RespuestaEnvioCorreoDto>> RegistrarEnvioAsync(SolicitudEnvioCorreoDto request,
        string defaultDbAlias, CancellationToken cancellationToken = default);
}

/// <summary>Registers durable pending email; a repeated key returns the original email.</summary>
public sealed class ServicioCorreo(IRepositorioCorreo repository) : IServicioCorreo
{
    public async Task<AppResponses<RespuestaEnvioCorreoDto>> RegistrarEnvioAsync(SolicitudEnvioCorreoDto request,
        string defaultDbAlias, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request is null) return Fail("EMAIL_REQUEST_REQUIRED", "La solicitud es obligatoria.");
        if (string.IsNullOrWhiteSpace(defaultDbAlias)) return Fail("EMAIL_REPOSITORY_DB_ALIAS_REQUIRED", "El alias de base es obligatorio.");
        if (string.IsNullOrWhiteSpace(request.IdempotencyKey)) return Fail("EMAIL_IDEMPOTENCY_KEY_REQUIRED", "La clave de idempotencia es obligatoria.");
        var key = request.IdempotencyKey.Trim();
        if (key.Length > 180) return Fail("EMAIL_IDEMPOTENCY_KEY_TOO_LONG", "La clave no puede superar 180 caracteres.");
        if (string.IsNullOrWhiteSpace(request.CodigoProceso) || string.IsNullOrWhiteSpace(request.EntidadNegocio)
            || string.IsNullOrWhiteSpace(request.IdEntidadNegocio) || string.IsNullOrWhiteSpace(request.CorrelationId)
            || string.IsNullOrWhiteSpace(request.Subject) || !ValidEmail(request.FromEmail)
            || request.To is null || request.To.Count == 0 || request.Cc is null || request.Bcc is null
            || request.To.Concat(request.Cc).Concat(request.Bcc).Any(d => d is null || !ValidEmail(d.Email))
            || (string.IsNullOrWhiteSpace(request.HtmlBody) && string.IsNullOrWhiteSpace(request.TextBody)))
            return Fail("EMAIL_REQUEST_INVALID", "La solicitud debe incluir referencias, remitente, destinatarios, asunto y contenido validos.");
        try
        {
            var existing = await repository.ObtenerEnvioPorIdempotenciaAsync(key, defaultDbAlias, cancellationToken);
            if (!existing.success) return Propagate(existing);
            if (existing.data is not null) return Success(existing.data, true);

            var process = await repository.ObtenerProcesoAsync(request.CodigoProceso.Trim(), defaultDbAlias, cancellationToken);
            if (!process.success) return Propagate(process);
            if (process.data is null) return Fail("EMAIL_PROCESS_NOT_FOUND", "El proceso de correo no esta activo.");
            if (process.data.RequiereRadicado != 0 && string.IsNullOrWhiteSpace(request.NumeroRadicado))
                return Fail("EMAIL_RADICADO_REQUIRED", "El proceso requiere numero de radicado.");
            var providerCode = string.IsNullOrWhiteSpace(request.ProveedorEnvio) ? process.data.ProveedorEnvioDefecto : request.ProveedorEnvio.Trim();
            var typeCode = string.IsNullOrWhiteSpace(request.TipoEnvio) ? process.data.TipoEnvioDefecto : request.TipoEnvio.Trim();
            var provider = await repository.ObtenerProveedorAsync(providerCode, defaultDbAlias, cancellationToken);
            if (!provider.success) return Propagate(provider);
            if (provider.data is null) return Fail("EMAIL_PROVIDER_NOT_FOUND", "El proveedor no esta activo.");
            var type = await repository.ObtenerTipoEnvioAsync(typeCode, defaultDbAlias, cancellationToken);
            if (!type.success) return Propagate(type);
            if (type.data is null) return Fail("EMAIL_TYPE_NOT_FOUND", "El tipo de envio no esta activo.");

            var entity = new RaEmailOutbox
            {
                IdEmailProceso = process.data.IdEmailProceso, CodigoProceso = request.CodigoProceso.Trim(),
                EntidadNegocio = request.EntidadNegocio.Trim(), IdEntidadNegocio = request.IdEntidadNegocio.Trim(),
                NumeroRadicado = request.NumeroRadicado, ReferenciaFuncional = request.ReferenciaFuncional,
                CorrelationId = request.CorrelationId.Trim(), IdempotencyKey = key, MessageId = Guid.NewGuid().ToString("N"),
                FromEmail = request.FromEmail.Trim(), FromName = request.FromName,
                ToEmails = JsonSerializer.Serialize(request.To), CcEmails = JsonSerializer.Serialize(request.Cc),
                BccEmails = JsonSerializer.Serialize(request.Bcc), Subject = request.Subject,
                HtmlBody = request.HtmlBody, TextBody = request.TextBody,
                ProveedorEnvio = providerCode, TipoEnvio = typeCode,
                RequiereCertificado = request.RequiereCertificado || process.data.RequiereCertificado != 0 ? 1 : 0,
                EstadoEnvio = "EN_COLA", TipoOperacion = "ENVIO", Estado = 1, QueuedAt = DateTime.UtcNow
            };
            cancellationToken.ThrowIfCancellationRequested();
            var registration = await repository.RegistrarEnvioAtomicoAsync(entity, defaultDbAlias, cancellationToken);
            if (registration.success)
            {
                entity.IdEmailOutbox = registration.data;
                return Success(entity, false);
            }
            if (registration.errors?.OfType<AppError>().Any(e => e.Code == "EMAIL_IDEMPOTENCY_DUPLICATE") != true)
                return Propagate(registration);

            // The losing transaction is already rolled back. Read the winner on a fresh connection.
            var winner = await repository.ObtenerEnvioPorIdempotenciaAsync(key, defaultDbAlias, cancellationToken);
            if (!winner.success) return Propagate(winner);
            return winner.data is not null ? Success(winner.data, true)
                : Fail("EMAIL_IDEMPOTENCY_ORPHAN", "La clave esta reservada pero no se pudo recuperar el envio original.");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return Fail("EMAIL_SERVICE_FAILED", "No fue posible registrar el correo."); }
    }

    private static bool ValidEmail(string? email) => !string.IsNullOrWhiteSpace(email)
        && email.Length <= 255 && new EmailAddressAttribute().IsValid(email.Trim());

    private static AppResponses<RespuestaEnvioCorreoDto> Success(RaEmailOutbox original, bool replay) => new()
    {
        success = true, message = replay ? "Se recupero el envio original." : "Correo registrado en cola.",
        data = new RespuestaEnvioCorreoDto
        {
            IdEmailOutbox = original.IdEmailOutbox, MessageId = original.MessageId, CorrelationId = original.CorrelationId,
            CodigoProceso = original.CodigoProceso ?? "", EntidadNegocio = original.EntidadNegocio ?? "",
            IdEntidadNegocio = original.IdEntidadNegocio ?? "", NumeroRadicado = original.NumeroRadicado,
            ReferenciaFuncional = original.ReferenciaFuncional, ProveedorEnvio = original.ProveedorEnvio,
            TipoEnvio = original.TipoEnvio, EstadoEnvio = original.EstadoEnvio, FueIdempotente = replay
        },
        meta = new AppMeta { RequestId = Guid.NewGuid().ToString("N"), Status = "OK" }, errors = Array.Empty<object>()
    };

    private static AppResponses<RespuestaEnvioCorreoDto> Propagate<T>(AppResponses<T> failure) => new()
    { success = false, message = failure.message, data = null!, errors = failure.errors, meta = failure.meta };

    private static AppResponses<RespuestaEnvioCorreoDto> Fail(string code, string message) => new()
    {
        success = false, message = message, data = null!,
        meta = new AppMeta { RequestId = Guid.NewGuid().ToString("N"), Status = "ERROR" },
        errors = new object[] { new AppError { Type = "Validation", Code = code, Message = message, UserMessage = message } }
    };
}
