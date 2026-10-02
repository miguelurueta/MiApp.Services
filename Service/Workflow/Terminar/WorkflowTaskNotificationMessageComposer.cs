using System.Net;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public sealed record WorkflowTaskNotificationMessage(
    string Subject,
    string HtmlBody,
    string TextBody);

public interface IWorkflowTaskNotificationMessageComposer
{
    WorkflowTaskNotificationMessage Compose(WorkflowTaskNotificationProjection projection);
}

/// <summary>
/// Produces the functional task-assignment content preserved from the legacy
/// Workflow implementation without reusing its unsafe HTML concatenation.
/// </summary>
public sealed class WorkflowTaskNotificationMessageComposer
    : IWorkflowTaskNotificationMessageComposer
{
    private const string ReviewInstruction =
        "Para revisar esta tarea, ingrese al módulo Flujo de trabajo del gestor web DocuArchi.net.";

    private const string GroupNote =
        "Nota: si esta tarea no aparece en su registro de tareas por trabajar, es posible que algún integrante de su grupo la esté trabajando.";

    public WorkflowTaskNotificationMessage Compose(
        WorkflowTaskNotificationProjection projection)
    {
        ArgumentNullException.ThrowIfNull(projection);
        if (!projection.HasConsistentDestination)
            throw new ArgumentException(
                "The Workflow notification destination is inconsistent.",
                nameof(projection));
        if (string.IsNullOrWhiteSpace(projection.Radicado)
            || string.IsNullOrWhiteSpace(projection.Tramite))
            throw new ArgumentException(
                "Radicado and tramite are required to compose the notification.",
                nameof(projection));

        var radicado = projection.Radicado.Trim();
        var tramite = projection.Tramite.Trim();
        var beneficiary = string.IsNullOrWhiteSpace(projection.Beneficiary)
            ? "No informado"
            : projection.Beneficiary.Trim();

        var subject =
            $"Asignación de tarea: {radicado} | Trámite: {tramite} | Remitente: {beneficiary}";
        var heading = projection.DestinationType switch
        {
            WorkflowTaskNotificationDestinationType.Individual =>
                $"Nueva tarea de usuario asignada bajo el radicado: {radicado}; trámite: {tramite}; remitente: {beneficiary}.",
            WorkflowTaskNotificationDestinationType.Group =>
                BuildGroupHeading(projection, radicado, tramite, beneficiary),
            _ => throw new ArgumentOutOfRangeException(
                nameof(projection), "Unsupported notification destination type.")
        };

        var textParts = projection.DestinationType
            == WorkflowTaskNotificationDestinationType.Group
            ? new[] { heading, ReviewInstruction, GroupNote }
            : new[] { heading, ReviewInstruction };
        var textBody = string.Join(Environment.NewLine + Environment.NewLine, textParts);
        var htmlBody = string.Join(
            Environment.NewLine,
            textParts.Select(value => $"<p>{WebUtility.HtmlEncode(value)}</p>"));

        return new WorkflowTaskNotificationMessage(subject, htmlBody, textBody);
    }

    private static string BuildGroupHeading(
        WorkflowTaskNotificationProjection projection,
        string radicado,
        string tramite,
        string beneficiary)
    {
        if (string.IsNullOrWhiteSpace(projection.DestinationName))
            throw new ArgumentException(
                "The destination group name is required to compose the notification.",
                nameof(projection));

        return $"Nueva tarea de tipo grupal asignada al grupo ({projection.DestinationName.Trim()}), bajo el radicado: {radicado}; trámite: {tramite}; remitente: {beneficiary}.";
    }
}
