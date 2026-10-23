using MiApp.Models.Models.Workflow.Terminar;

namespace MiApp.Services.Service.Workflow.Terminar;

public static class WorkflowDocumentRequirementCodes
{
    public const string Authorization = "authorization";
    public const string DigitalSignatureAuthorization = "digitalSignatureAuthorization";
    public const string CopyStructure = "copyStructure";
    public const string AssignCaseFile = "assignCaseFile";
    public const string DigitalSignature = "digitalSignature";
    public const string CompleteStructureCopy = "completeStructureCopy";
}

public enum WorkflowRequirementReadStatus
{
    Satisfied = 1,
    Unsatisfied = 2,
    Indeterminate = 3
}

public sealed record WorkflowDocumentRequirementContext(
    long TaskId,
    int WorkflowUserId,
    long ConnectorId,
    int DestinationActivityId,
    ConnectorSource ConnectorSource);

public sealed record WorkflowRequirementReadResult(WorkflowRequirementReadStatus Status);

public interface IWorkflowDocumentRequirementReader
{
    string RequirementCode { get; }

    Task<WorkflowRequirementReadResult> ReadAsync(
        WorkflowDocumentRequirementContext context,
        CancellationToken cancellationToken);
}

public sealed record WorkflowDocumentRequirementEvaluationResult(
    bool Allowed,
    IReadOnlySet<string> SatisfiedRequirements,
    IReadOnlyList<ConnectorRuleViolation> Violations)
{
    public IReadOnlyDictionary<string, WorkflowFailureCause> FailureCauses { get; init; } = new Dictionary<string, WorkflowFailureCause>();
}

public interface IWorkflowDocumentRequirementEvaluator
{
    Task<WorkflowDocumentRequirementEvaluationResult> EvaluateAsync(
        ResolvedTransitionConnector connector,
        WorkflowDocumentRequirementContext context,
        CancellationToken cancellationToken);
}

/// <summary>
/// Evaluates only enabled documentary requirements. An enabled rule without
/// exactly one modern reader fails closed and never reaches the unit of work.
/// </summary>
public sealed class WorkflowDocumentRequirementEvaluator(
    IEnumerable<IWorkflowDocumentRequirementReader> readers)
    : IWorkflowDocumentRequirementEvaluator
{
    public async Task<WorkflowDocumentRequirementEvaluationResult> EvaluateAsync(
        ResolvedTransitionConnector connector,
        WorkflowDocumentRequirementContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connector);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        var byCode = readers
            .GroupBy(reader => reader.RequirementCode, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
        var satisfied = new HashSet<string>(StringComparer.Ordinal);
        var violations = new List<ConnectorRuleViolation>();
        var causes = new Dictionary<string, WorkflowFailureCause>(StringComparer.Ordinal);

        foreach (var requirement in GetConfiguredRequirements(connector.Rules))
        {
            if (!requirement.Required)
            {
                continue;
            }

            if (!byCode.TryGetValue(requirement.Code, out var matches) || matches.Length != 1)
            {
                violations.Add(ConfigurationIncomplete(requirement.Code));
                causes[requirement.Code] = matches is null ? WorkflowFailureCause.ReaderMissing : WorkflowFailureCause.ReaderAmbiguous;
                continue;
            }

            var result = await matches[0].ReadAsync(context, cancellationToken).ConfigureAwait(false);
            if (result.Status == WorkflowRequirementReadStatus.Satisfied)
            {
                satisfied.Add(requirement.Code);
            }
            else if (result.Status == WorkflowRequirementReadStatus.Unsatisfied)
            {
                causes[requirement.Code] = WorkflowFailureCause.Unsatisfied;
                violations.Add(new ConnectorRuleViolation(
                    "WORKFLOW_RULE_VALIDATION_FAILED",
                    "La tarea no cumple un requisito documental obligatorio.",
                    requirement.Code,
                    "Error"));
            }
            else
            {
                causes[requirement.Code] = WorkflowFailureCause.Indeterminate;
                violations.Add(ConfigurationIncomplete(requirement.Code));
            }
        }

        return new WorkflowDocumentRequirementEvaluationResult(
            violations.Count == 0,
            satisfied,
            violations) { FailureCauses = causes };
    }

    private static IEnumerable<(string Code, bool Required)> GetConfiguredRequirements(ConnectorRuleSet rules)
    {
        yield return Required(WorkflowDocumentRequirementCodes.Authorization, rules.RequiresAuthorization);
        yield return Required(WorkflowDocumentRequirementCodes.DigitalSignatureAuthorization, rules.RequiresDigitalSignatureAuthorization);
        yield return Required(WorkflowDocumentRequirementCodes.CopyStructure, rules.CopiesStructure);
        yield return Required(WorkflowDocumentRequirementCodes.AssignCaseFile, rules.AssignsCaseFile);
        yield return Required(WorkflowDocumentRequirementCodes.DigitalSignature, rules.RequiresDigitalSignature);
        yield return Required(WorkflowDocumentRequirementCodes.CompleteStructureCopy, rules.CopiesCompleteStructure);
    }

    private static (string Code, bool Required) Required(string code, bool? configured) =>
        (code, configured == true);

    private static ConnectorRuleViolation ConfigurationIncomplete(string code) => new(
        "WORKFLOW_TRANSITION_CONFIGURATION_INCOMPLETE",
        "No está disponible la validación moderna de un requisito obligatorio.",
        code,
        "Error");
}
