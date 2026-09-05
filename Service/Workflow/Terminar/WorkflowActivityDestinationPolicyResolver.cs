using MiApp.Repository.Repositorio.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowNormalDestinationPolicy
{
    Ordinary = 0,
    ResponsibleUser = 1,
    FilingResponsibleUser = 2
}

public sealed record ResolvedWorkflowActivityPolicy(
    WorkflowActivityMetadata Activity,
    WorkflowNormalDestinationPolicy DestinationPolicy);

public interface IWorkflowActivityDestinationPolicyResolver
{
    Task<ResolvedWorkflowActivityPolicy?> ResolveAsync(
        int activityId,
        string workflowAlias,
        CancellationToken cancellationToken);
}

/// <summary>
/// TerminarTarea is Normal by default. Activity metadata only selects either
/// of the two server-side destination variants; it never selects a different
/// termination operation and deliberately ignores actividad_final.
/// </summary>
public sealed class WorkflowActivityDestinationPolicyResolver(
    IWorkflowActivityMetadataRepository repository)
    : IWorkflowActivityDestinationPolicyResolver
{
    public async Task<ResolvedWorkflowActivityPolicy?> ResolveAsync(
        int activityId,
        string workflowAlias,
        CancellationToken cancellationToken)
    {
        var matches = await repository.FindAsync(activityId, workflowAlias, cancellationToken)
            .ConfigureAwait(false);
        if (matches.Count != 1)
        {
            return null;
        }

        var activity = matches[0];
        var policy = activity.ActivityTypeName.Trim().ToUpperInvariant() switch
        {
            "USUARIORESPONSABLE" => WorkflowNormalDestinationPolicy.ResponsibleUser,
            "USUARIORESPONSABLERADICADOR" => WorkflowNormalDestinationPolicy.FilingResponsibleUser,
            _ => WorkflowNormalDestinationPolicy.Ordinary
        };

        return new ResolvedWorkflowActivityPolicy(activity, policy);
    }
}
