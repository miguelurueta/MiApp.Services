using AutoMapper;
using MiApp.DTOs.DTOs.Workflow.Terminar;
using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Mapping.Workflow.Terminar;

/// <summary>
/// Keys supplied only by the controller after route, claims and header binding.
/// They deliberately are not JSON property names and never originate in the
/// request body.
/// </summary>
public static class WorkflowTerminationMappingContextKeys
{
    public const string TaskId = "workflowTermination.taskId";
    public const string WorkflowUserId = "workflowTermination.workflowUserId";
    public const string CompanyId = "workflowTermination.companyId";
    public const string IdempotencyKey = "workflowTermination.idempotencyKey";
    public const string PayloadHash = "workflowTermination.payloadHash";
}

public static class CompleteWorkflowTaskMapping
{
    public static void Register(Profile profile)
    {
        profile.CreateMap<CompleteWorkflowTaskRequestDto, CompleteWorkflowTaskCommand>(MemberList.None)
            .ConstructUsing((source, context) => new CompleteWorkflowTaskCommand(
                GetRequiredItem<long>(context, WorkflowTerminationMappingContextKeys.TaskId),
                GetRequiredItem<int>(context, WorkflowTerminationMappingContextKeys.WorkflowUserId),
                source.TokenVersion,
                source.IdConector,
                source.PolicyVersion,
                source.ManagedDestinationPreviewToken,
                GetRequiredItem<WorkflowIdempotencyKey>(context, WorkflowTerminationMappingContextKeys.IdempotencyKey),
                GetRequiredItem<WorkflowPayloadHash>(context, WorkflowTerminationMappingContextKeys.PayloadHash))
            {
                CompanyId = GetRequiredItem<int>(context, WorkflowTerminationMappingContextKeys.CompanyId)
            });

        profile.CreateMap<CompleteWorkflowTaskResult, CompleteWorkflowTaskResponseDto>(MemberList.None)
            .ConstructUsing(source => new CompleteWorkflowTaskResponseDto(
                source.ClosedTaskId,
                source.SuccessorTaskId,
                source.RadicacionUpdated,
                WorkflowTransitionConsistencyDto.AtomicRequired,
                source.AuditLogId,
                source.CreatedStateId,
                source.Operation.ToString()));
    }

    private static T GetRequiredItem<T>(ResolutionContext context, string key)
    {
        if (!context.TryGetItems(out var items)
            || !items.TryGetValue(key, out var value)
            || value is not T typedValue)
        {
            throw new InvalidOperationException($"The server-bound mapping item '{key}' is required.");
        }

        return typedValue;
    }
}
