using MiApp.Models.Models.Workflow.Terminar;
using MiApp.Repository.Repositorio.Workflow.Terminar;
using MiApp.Services.Service.Seguridad.Autorizacion.CurrentClaim;

namespace MiApp.Services.Service.Workflow.Terminar;

public enum WorkflowPreviewAuthorizationStatus
{
    Authorized = 1,
    Denied = 2,
    ConfigurationIncomplete = 3,
    UnexpectedFailure = 4
}

public sealed record WorkflowPreviewAuthorizationResult(
    WorkflowPreviewAuthorizationStatus Status,
    WorkflowPreviewIdentity? Identity = null)
{
    public WorkflowTerminationDiagnostic? Diagnostic { get; init; }
}

public interface IWorkflowPreviewAuthorizationService
{
    Task<WorkflowPreviewAuthorizationResult> ResolveAsync(CancellationToken cancellationToken);
}

public sealed class WorkflowPreviewAuthorizationService(
    ICurrentUserService currentUser,
    IWorkflowPreviewIdentityRepository identityRepository)
    : IWorkflowPreviewAuthorizationService
{
    public async Task<WorkflowPreviewAuthorizationResult> ResolveAsync(CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            var managementUserId = currentUser.UsuarioIdInt;
            var workflowAlias = currentUser.GetClaimValue("defaulaliaswf")?.Trim();
            if (managementUserId <= 0 || string.IsNullOrWhiteSpace(workflowAlias))
                return new(WorkflowPreviewAuthorizationStatus.Denied);

            var rows = await identityRepository
                .FindByManagementUserAsync(managementUserId, workflowAlias, cancellationToken)
                .ConfigureAwait(false);

            if (rows.Count == 0)
                return new(WorkflowPreviewAuthorizationStatus.Denied);
            if (rows.Count != 1)
                return new(WorkflowPreviewAuthorizationStatus.ConfigurationIncomplete);

            var row = rows[0];
            if (row.WorkflowUserId <= 0 || row.WorkflowGroupId <= 0 || row.WorkflowRouteId <= 0)
                return new(WorkflowPreviewAuthorizationStatus.ConfigurationIncomplete);

            return new(
                WorkflowPreviewAuthorizationStatus.Authorized,
                new WorkflowPreviewIdentity(
                    managementUserId,
                    row.WorkflowUserId,
                    row.WorkflowGroupId,
                    row.WorkflowRouteId,
                    workflowAlias));
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return new(WorkflowPreviewAuthorizationStatus.UnexpectedFailure)
            { Diagnostic = Errors.WorkflowTerminationDiagnostics.FromException(exception, WorkflowFailureOperation.ReadIdentity) };
        }
    }
}
