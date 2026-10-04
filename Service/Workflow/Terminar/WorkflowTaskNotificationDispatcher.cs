using System.Text.RegularExpressions;
using MiApp.DTOs.DTOs.Email.Core;
using MiApp.DTOs.DTOs.Errors;
using MiApp.DTOs.DTOs.Utilidades;
using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Email;

namespace MiApp.Services.Service.Workflow.Terminar;

public sealed partial class WorkflowTaskNotificationDispatcher(
    IWorkflowTaskNotificationContextRepository contextRepository,
    IWorkflowTaskNotificationRecipientRepository recipientRepository,
    IWorkflowTaskNotificationMessageComposer messageComposer,
    IWorkflowTaskEmailDispatchRequestFactory requestFactory,
    IServiceDespachoCorreo emailService) : IWorkflowTaskNotificationDispatcher
{
    public async Task<WorkflowTaskNotificationResult> DispatchAsync(
        TrustedWorkflowTaskNotificationReference reference,
        string workflowAlias,
        int companyId,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentException.ThrowIfNullOrWhiteSpace(workflowAlias);
        if (companyId <= 0) throw new ArgumentOutOfRangeException(nameof(companyId));
        if (!reference.EmailEnabled)
            return WorkflowTaskNotificationResult.NotRequested;

        var context = await contextRepository.ResolveAsync(
                reference,
                workflowAlias,
                cancellationToken)
            .ConfigureAwait(false);
        if (!context.IsReady)
            return Warning("EMAIL_NOTIFICATION_CONTEXT_UNAVAILABLE");

        var projection = context.Projection!;
        var recipients = projection.DestinationType switch
        {
            WorkflowTaskNotificationDestinationType.Individual =>
                await recipientRepository.ResolveIndividualAsync(
                        projection.WorkflowUserId!.Value,
                        workflowAlias,
                        cancellationToken)
                    .ConfigureAwait(false),
            WorkflowTaskNotificationDestinationType.Group =>
                await recipientRepository.ResolveGroupAsync(
                        projection.WorkflowGroupId!.Value,
                        workflowAlias,
                        cancellationToken)
                    .ConfigureAwait(false),
            _ => []
        };
        if (recipients.Count == 0)
            return Warning("EMAIL_NOTIFICATION_NO_RECIPIENT");

        var message = messageComposer.Compose(projection);
        var request = requestFactory.Create(projection, recipients, message);
        var response = await emailService.SolicitarEnvioAsync(
                request,
                workflowAlias,
                companyId,
                cancellationToken)
            .ConfigureAwait(false);

        return MapResponse(response);
    }

    private static WorkflowTaskNotificationResult MapResponse(
        AppResponses<RespuestaEnvioCorreoDto> response)
    {
        ArgumentNullException.ThrowIfNull(response);
        var partial = string.Equals(
                response.meta?.Status,
                "partial_success",
                StringComparison.OrdinalIgnoreCase)
            || MetadataFlag(response, "PartialSuccess");
        var persisted = MetadataFlag(response, "persisted");
        var data = response.data;

        if (response.success)
        {
            return Result(
                partial
                    ? WorkflowTaskNotificationStatus.Warning
                    : WorkflowTaskNotificationStatus.Accepted,
                partial ? "EMAIL_PARTIAL_SUCCESS" : null,
                data);
        }

        var code = ErrorCode(response)
            ?? (persisted
                ? "EMAIL_DISPATCH_PERSISTED_WARNING"
                : "EMAIL_DISPATCH_REJECTED");
        return Result(
            WorkflowTaskNotificationStatus.Warning,
            code,
            data);
    }

    private static WorkflowTaskNotificationResult Result(
        WorkflowTaskNotificationStatus status,
        string? warningCode,
        RespuestaEnvioCorreoDto? data) => new(
        status,
        warningCode,
        data?.IdEmailOutbox,
        Clean(data?.MessageId),
        Clean(data?.CorrelationId),
        Clean(data?.ProveedorEnvio),
        Clean(data?.TipoEnvio),
        Clean(data?.EstadoEnvio),
        data?.FueIdempotente ?? false);

    private static WorkflowTaskNotificationResult Warning(string code) =>
        new(WorkflowTaskNotificationStatus.Warning, code);

    private static string? ErrorCode(
        AppResponses<RespuestaEnvioCorreoDto> response) =>
        response.errors?
            .OfType<AppError>()
            .Select(value => value.Code?.Trim())
            .FirstOrDefault(value =>
                value is not null && SafeCode().IsMatch(value));

    private static bool MetadataFlag(
        AppResponses<RespuestaEnvioCorreoDto> response,
        string key)
    {
        if (response.meta?.Metadata is null
            || !response.meta.Metadata.TryGetValue(key, out var value))
            return false;

        return value is true
            || value is string text
            && bool.TryParse(text, out var parsed)
            && parsed;
    }

    private static string? Clean(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    [GeneratedRegex("^[A-Z][A-Z0-9_]{0,79}$", RegexOptions.CultureInvariant)]
    private static partial Regex SafeCode();
}
