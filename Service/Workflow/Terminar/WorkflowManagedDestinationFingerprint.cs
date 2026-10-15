using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public sealed record WorkflowManagedDestinationFingerprintInput(
    WorkflowManagedDestinationResolution Resolution,
    DateTime? ResponseDateUtc,
    int? ResponseState,
    int? ApprovalState,
    DateTime? ApprovalDateUtc,
    bool HasPendingApproval);

public interface IWorkflowManagedDestinationFingerprint
{
    string Compute(WorkflowManagedDestinationFingerprintInput input);
}

public sealed class WorkflowManagedDestinationFingerprint : IWorkflowManagedDestinationFingerprint
{
    public string Compute(WorkflowManagedDestinationFingerprintInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Resolution);
        var value = input.Resolution;
        var canonical = string.Join("\n",
        [
            "managed-destination-v1",
            value.PolicyVersion,
            Number(value.RadicacionStateId),
            Number(value.TaskId),
            Number(value.TokenVersion),
            Number(value.ManagementActorId),
            Number(value.WorkflowActorId),
            Number(value.RouteId),
            Number(value.SourceActivityId),
            Number(value.FlowId),
            Number(value.FlowActivityId),
            Number(value.ResponseId),
            value.ResponseRequiresBinding ? "1" : "0",
            Number(value.TemplateId),
            Number(value.InternalResponsibleId),
            Number(value.DestinationWorkflowUserId),
            Number(value.DestinationWorkflowGroupId),
            Number(value.DestinationActivityId),
            input.ResponseDateUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "-",
            Number(input.ResponseState),
            Number(input.ApprovalState),
            input.ApprovalDateUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? "-",
            input.HasPendingApproval ? "1" : "0"
        ]);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private static string Number(IFormattable? value) =>
        value?.ToString(null, CultureInfo.InvariantCulture) ?? "-";
}
