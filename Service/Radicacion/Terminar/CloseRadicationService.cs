using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using MiApp.DTOs.DTOs.Radicacion.Terminar;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Radicacion.Terminar;
using MiApp.Repository.Repositorio.Radicacion.Terminar;
using MiApp.Services.Service.Radicacion.Terminar.Errors;

namespace MiApp.Services.Service.Radicacion.Terminar;

public interface ICloseRadicationService
{
    Task<AppResponses<CloseRadicationResponseDto>> CloseAsync(long idEstadoRadicado, int userId, string alias,
        string? key, CloseRadicationRequestDto? request, string requestId, string? ip, CancellationToken ct);
}

public sealed class CloseRadicationService(ICloseRadicationRepository repository, ILogger<CloseRadicationService> logger) : ICloseRadicationService
{
    public async Task<AppResponses<CloseRadicationResponseDto>> CloseAsync(long idEstadoRadicado, int userId,
        string alias, string? key, CloseRadicationRequestDto? request, string requestId, string? ip, CancellationToken ct)
    {
        requestId = CloseRadicationSanitizacion.RequestId(requestId);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            if (userId <= 0 || string.IsNullOrWhiteSpace(alias))
                throw new CloseRadicationException(CloseRadicationFailureKind.AccessDenied, "authorization", "CLAIMS_INVALID");
            if (idEstadoRadicado <= 0 || string.IsNullOrWhiteSpace(key) || key.Length > 128 || key.Any(char.IsControl)
                || request == null || request.PolicyVersion != "1.0" || !request.Confirmed)
                throw new CloseRadicationException(CloseRadicationFailureKind.InvalidRequest, "validation", "REQUEST_INVALID");
            var canonical = JsonSerializer.Serialize(new { IdEstadoRadicado = idEstadoRadicado, IdUsuarioGestion = userId,
                Operation = "CLOSE_RADICATION", request.PolicyVersion, request.Confirmed });
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
            var result = await repository.CloseAsync(new(idEstadoRadicado, userId, alias.Trim(), key, hash,
                request.PolicyVersion, requestId, IPAddress.TryParse(ip, out var address) ? address.ToString() : string.Empty),
                record => RadicationCompletionPolicyRules.Evaluate(record).Mode == RadicationCompletionMode.CloseRadication, ct);
            logger.LogInformation("CloseRadication requestId={requestId} stage={stage} operation={operation} errorCode={errorCode} metaStatus={metaStatus} durationMs={durationMs} usuarioId={usuarioId}",
                requestId, "completion", "CloseRadication", "", result.Replayed ? "replayed" : "ok", stopwatch.ElapsedMilliseconds, userId);
            return new() { success = true, message = "RADICATION_CLOSED", errors = [],
                data = new(result.IdEstadoRadicado, result.PreviousState, result.CurrentState, result.ClosedAtUtc, result.Replayed, result.AuditId),
                meta = new AppMeta { Status = result.Replayed ? "replayed" : "ok", RequestId = requestId, ResponseVersion = "1.0" } };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            var failure = ex as CloseRadicationException ?? new(CloseRadicationFailureKind.Unexpected, "operation", "UNEXPECTED_FAILURE", ex);
            var response = CloseRadicationErrorResponseFactory.Create<CloseRadicationResponseDto>(failure, requestId);
            logger.LogWarning("CloseRadication requestId={requestId} stage={stage} operation={operation} errorCode={errorCode} metaStatus={metaStatus} durationMs={durationMs} usuarioId={usuarioId} technicalCode={technicalCode} rollbackFailed={rollbackFailed}",
                requestId, response.meta!.Metadata!["Stage"], "CloseRadication", response.message, response.meta.Status,
                stopwatch.ElapsedMilliseconds, userId > 0 ? userId : null, response.meta.Metadata["TechnicalCode"], failure.RollbackFailure != null);
            return response;
        }
    }
}
