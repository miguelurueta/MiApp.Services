using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public sealed record WorkflowManagedResponseRequirements(
    bool RequiresConfirmation,
    bool RequiresResponseRadicado,
    bool RequiresDocument,
    bool RequiresPhysicalShipping);

public interface IWorkflowManagedResponseEvaluator
{
    WorkflowManagedDestinationStatus Evaluate(
        WorkflowManagedResponseRow response,
        WorkflowManagedResponseRequirements requirements);
}

public sealed class WorkflowManagedResponseEvaluator : IWorkflowManagedResponseEvaluator
{
    public WorkflowManagedDestinationStatus Evaluate(
        WorkflowManagedResponseRow response,
        WorkflowManagedResponseRequirements requirements)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(requirements);

        if (response.ResponseId <= 0 || response.WorkflowTaskId <= 0
            || response.InternalResponsibleId <= 0
            || string.IsNullOrWhiteSpace(response.Radicado))
            return WorkflowManagedDestinationStatus.ResponseOwnershipMismatch;

        if (!requirements.RequiresConfirmation)
            return WorkflowManagedDestinationStatus.Ready;

        if (!response.ResponseDate.HasValue)
            return WorkflowManagedDestinationStatus.ResponseIncomplete;

        if (response.ResponseState is not 2)
            return WorkflowManagedDestinationStatus.ResponseIncomplete;

        if (requirements.RequiresResponseRadicado
            && string.IsNullOrWhiteSpace(response.ResponseRadicado))
            return WorkflowManagedDestinationStatus.ResponseIncomplete;

        if (requirements.RequiresDocument
            && (response.ResponseDocumentId is not > 0
                || string.IsNullOrWhiteSpace(response.ResponseCabinet)))
            return WorkflowManagedDestinationStatus.ResponseIncomplete;

        if (requirements.RequiresPhysicalShipping
            && (string.IsNullOrWhiteSpace(response.DeliveryMethod)
                || string.IsNullOrWhiteSpace(response.ShippingCompany)
                || string.IsNullOrWhiteSpace(response.ShippingGuide)
                || !response.ShippingDate.HasValue))
            return WorkflowManagedDestinationStatus.ResponseIncomplete;

        if (response.ApprovalRequestId is > 0 && !response.ApprovalDate.HasValue)
            return WorkflowManagedDestinationStatus.ApprovalPending;

        return WorkflowManagedDestinationStatus.Ready;
    }
}
